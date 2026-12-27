"""GPT-SoVITS v5 常驻 worker —— ComfyDock 自持（runtime/sovits）。

形态：一次性常驻子进程，stdin/stdout 行协议（每行一个 JSON 请求 / 响应）。
不启 ComfyUI 服务、不开端口；解释器 = 本机 ComfyUI 的 python_embeded。
推理代码 = runtime/sovits/GPT_SoVITS（上游 RVC-Boss/GPT-SoVITS @ cuda_graph_accel_v5，MIT），
仅把「预训练模型根」改成可配（环境变量 SOVITS_PRETRAINED_ROOT / SOVITS_G2PW_DIR / bert_path）。

模型根（--models-root，默认 <ComfyUI>/models/SoVITS）：
    pretrained/  s1v3.ckpt · gsv-v5-pretrained/{s2Gv5turbo.pth, s2Gv5dev.pth, vocoder.pth}
                 · chinese-hubert-base · chinese-roberta-wwm-ext-large · G2PWModel · sv · fast_langdetect
    voices/GPT_weights/*.ckpt     用户微调的 GPT 权重
    voices/SoVITS_weights/*.pth   用户微调的 SoVITS 权重

请求 / 响应：
    {"op":"ping"}                                                          -> {"ok":true,"pong":true}
    {"op":"models"}                                                        -> {"ok":true,"gpt":[…],"sovits":[…]}
    {"op":"load","gpt":"default","sovits":"v5turbo"}                       -> {"ok":true,"version":…,"gpt":…,"sovits":…}
    {"op":"tts","text":…,"text_lang":"zh","ref_audio_path":…,"prompt_text":…,"prompt_lang":"zh", …}
                                                                           -> {"ok":true,"out":…,"seconds":…,"sample_rate":…}
    {"op":"stop"}

v5 两个变体：v5turbo（4 步）· v5dev（32 步 + cfg 1.3）。默认 v5turbo。
"""

import argparse
import json
import os
import sys
import time
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))

_PROTO = None
_RUNNER = None
_TTS_MOD = None


def log(msg):
    """诊断走 stderr——stdout 只留协议行。"""
    sys.stderr.write(str(msg) + "\n")
    sys.stderr.flush()


def emit(obj):
    """写一行协议 JSON。"""
    _PROTO.write(json.dumps(obj, ensure_ascii=True) + "\n")
    _PROTO.flush()


def _setup_env(models_root):
    pretrained = os.path.join(models_root, "pretrained")
    os.environ["SOVITS_PRETRAINED_ROOT"] = pretrained
    os.environ.setdefault("bert_path", os.path.join(pretrained, "chinese-roberta-wwm-ext-large"))
    os.environ.setdefault("SOVITS_G2PW_DIR", os.path.join(pretrained, "G2PWModel"))
    _nltk = os.path.join(pretrained, "nltk_data")
    if os.path.isdir(_nltk):
        os.environ["NLTK_DATA"] = _nltk
    os.chdir(HERE)
    if HERE not in sys.path:
        sys.path.insert(0, HERE)
    gsv = os.path.join(HERE, "GPT_SoVITS")
    if gsv not in sys.path:
        sys.path.insert(0, gsv)


def _list_files(folder, exts):
    out = []
    if os.path.isdir(folder):
        for name in sorted(os.listdir(folder)):
            p = os.path.join(folder, name)
            if os.path.isfile(p) and os.path.splitext(name)[1].lower() in exts:
                out.append((name, p))
    return out


class Runner:
    """加载并持有 TTS 管线（换代即换 TTS 对象）。"""

    def __init__(self, models_root, device):
        self.models_root = models_root
        self.pretrained = os.path.join(models_root, "pretrained")
        self.voices_gpt = os.path.join(models_root, "voices", "GPT_weights")
        self.voices_sovits = os.path.join(models_root, "voices", "SoVITS_weights")
        self.device = device if device in ("cuda", "cpu") else (
            "cuda" if _tts_torch_cuda() else "cpu")
        self.pipeline = None
        self.key = None
        self.version = ""

    # ---- 模型清单 -------------------------------------------------------

    def list_models(self):
        gpt = [{
            "id": "default",
            "name": "s1v3（默认底模）",
            "path": os.path.join(self.pretrained, "s1v3.ckpt"),
        }]
        for name, p in _list_files(self.voices_gpt, {".ckpt", ".pth"}):
            gpt.append({"id": name, "name": name, "path": p})

        sovits = []
        for vid, label, fn in (
            ("v5turbo", "v5turbo · 4 步（默认）", "s2Gv5turbo.pth"),
            ("v5dev", "v5dev · 32 步", "s2Gv5dev.pth"),
        ):
            p = os.path.join(self.pretrained, "gsv-v5-pretrained", fn)
            sovits.append({"id": vid, "name": label, "path": p})
        for name, p in _list_files(self.voices_sovits, {".pth", ".ckpt"}):
            sovits.append({"id": name, "name": name, "path": p})
        return {"ok": True, "gpt": gpt, "sovits": sovits, "device": self.device}

    def _resolve(self, kind, key):
        key = (key or "").strip()
        if kind == "gpt":
            if key in ("", "default", "s1v3.ckpt"):
                p = os.path.join(self.pretrained, "s1v3.ckpt")
                if not os.path.isfile(p):
                    raise FileNotFoundError("缺少默认 GPT 底模：" + p)
                return "default", p
            folder = self.voices_gpt
        else:
            if key in ("", "v5turbo"):
                p = os.path.join(self.pretrained, "gsv-v5-pretrained", "s2Gv5turbo.pth")
                if not os.path.isfile(p):
                    raise FileNotFoundError("缺少 v5turbo 权重：" + p)
                return "v5turbo", p
            if key == "v5dev":
                p = os.path.join(self.pretrained, "gsv-v5-pretrained", "s2Gv5dev.pth")
                if not os.path.isfile(p):
                    raise FileNotFoundError("缺少 v5dev 权重：" + p)
                return "v5dev", p
            folder = self.voices_sovits
        if os.path.isabs(key) and os.path.isfile(key):
            return os.path.basename(key), key
        p = os.path.join(folder, key)
        if os.path.isfile(p):
            return key, p
        # 允许不带后缀
        for ext in (".ckpt", ".pth"):
            if os.path.isfile(p + ext):
                return key + ext, p + ext
        raise FileNotFoundError("找不到权重：%s（%s）" % (key, folder))

    # ---- 加载 -----------------------------------------------------------

    def load(self, gpt_key, sovits_key, device=None, is_half=None, force=False):
        TTS, TTS_Config, get_ver = _TTS_MOD
        gpt_id, gpt_path = self._resolve("gpt", gpt_key)
        sov_id, sov_path = self._resolve("sovits", sovits_key)
        dev = device or self.device
        if dev == "auto":
            dev = "cuda" if _tts_torch_cuda() else "cpu"
        half = True if is_half is None else bool(is_half)
        if dev == "cpu":
            half = False

        if sov_id in ("v5turbo", "v5dev"):
            version = sov_id
        else:
            _, version, _ = get_ver(sov_path)
        if version not in ("v1", "v2", "v3", "v4", "v2Pro", "v2ProPlus", "v5dev", "v5turbo"):
            raise ValueError("无法识别的权重版本：%s（%s）" % (version, sov_path))

        key = (gpt_path, sov_path, dev, half, version)
        if (not force) and self.pipeline is not None and self.key == key:
            return {
                "ok": True, "cached": True, "version": version, "gpt": gpt_id, "sovits": sov_id,
                "device": dev, "is_half": half,
            }

        # 换模型：先放旧的
        self.pipeline = None
        self.key = None
        t0 = time.time()
        custom = {
            "device": dev,
            "is_half": half,
            "version": version,
            "t2s_weights_path": gpt_path,
            "vits_weights_path": sov_path,
            "cnhuhbert_base_path": os.path.join(self.pretrained, "chinese-hubert-base"),
            "bert_base_path": os.path.join(self.pretrained, "chinese-roberta-wwm-ext-large"),
        }
        cfg = TTS_Config({"custom": custom})
        for _v, _fn in (("v5turbo", "s2Gv5turbo.pth"), ("v5dev", "s2Gv5dev.pth")):
            cfg.default_configs[_v]["vits_weights_path"] = os.path.join(self.pretrained, "gsv-v5-pretrained", _fn)
            cfg.default_configs[_v]["t2s_weights_path"] = os.path.join(self.pretrained, "s1v3.ckpt")
        pipeline = TTS(cfg)
        self.pipeline = pipeline
        self.key = key
        self.version = version
        return {
            "ok": True, "cached": False, "version": version, "gpt": gpt_id, "sovits": sov_id,
            "device": dev, "is_half": half, "load_seconds": round(time.time() - t0, 2),
        }

    def require(self):
        if self.pipeline is None:
            raise RuntimeError("尚未加载模型——先 load")
        return self.pipeline

    # ---- 推理 -----------------------------------------------------------

    def tts(self, req):
        pipeline = self.require()
        inputs = {
            "text": req.get("text") or "",
            "text_lang": req.get("text_lang") or "zh",
            "ref_audio_path": req.get("ref_audio_path") or "",
            "aux_ref_audio_paths": [],
            "prompt_text": req.get("prompt_text") or "",
            "prompt_lang": req.get("prompt_lang") or "zh",
            "top_k": int(req.get("top_k") if req.get("top_k") is not None else 15),
            "top_p": float(req.get("top_p") if req.get("top_p") is not None else 1.0),
            "temperature": float(req.get("temperature") if req.get("temperature") is not None else 1.0),
            "text_split_method": req.get("text_split_method") or "cut5",
            "batch_size": 1,
            "batch_threshold": 0.75,
            "split_bucket": bool(req.get("split_bucket", True)),
            "speed_factor": float(req.get("speed_factor") if req.get("speed_factor") is not None else 1.0),
            "fragment_interval": 0.3,
            "seed": int(req.get("seed") if req.get("seed") is not None else -1),
            "parallel_infer": bool(req.get("parallel_infer", True)),
            "repetition_penalty": float(req.get("repetition_penalty") if req.get("repetition_penalty") is not None else 1.35),
            "sample_steps": req.get("sample_steps"),
            "cfg_rate": req.get("cfg_rate"),
            "streaming_mode": False,
            "return_fragment": False,
            "super_sampling": False,
            "use_cuda_graph": bool(req.get("use_cuda_graph", True)),
            "use_flash_attention": bool(req.get("use_flash_attention", True)),
        }
        if not inputs["text"].strip():
            raise ValueError("text 为空")
        if not inputs["ref_audio_path"]:
            raise ValueError("ref_audio_path 为空（GPT-SoVITS 需要参考音频）")
        if not os.path.isfile(inputs["ref_audio_path"]):
            raise FileNotFoundError("参考音频不存在：" + inputs["ref_audio_path"])

        out = req.get("out") or ""
        if not out:
            raise ValueError("out 为空")
        os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)

        t0 = time.time()
        gen = pipeline.run(inputs)
        sr, audio = next(gen)
        try:
            gen.close()
        except Exception:  # noqa: BLE001
            pass
        import soundfile as sf
        sf.write(out, audio, sr)
        seconds = (len(audio) / float(sr)) if sr else 0.0
        return {
            "ok": True,
            "out": out,
            "seconds": round(seconds, 3),
            "sample_rate": sr,
            "elapsed_ms": int((time.time() - t0) * 1000),
            "chars": len(inputs["text"]),
            "version": self.version,
        }


def _tts_torch_cuda():
    import torch
    return bool(torch.cuda.is_available())


def handle(req):
    op = (req.get("op") or "").strip().lower()
    if op == "ping":
        return {"ok": True, "pong": True}
    if op == "models":
        return _RUNNER.list_models()
    if op == "load":
        return _RUNNER.load(req.get("gpt"), req.get("sovits"), req.get("device"), req.get("is_half"), bool(req.get("force")))
    if op == "tts":
        return _RUNNER.tts(req)
    if op == "stop":
        return {"ok": True, "stopped": True}
    raise ValueError("未知 op：%s" % op)


def main():
    global _PROTO, _RUNNER, _TTS_MOD

    ap = argparse.ArgumentParser()
    ap.add_argument("--models-root", default="")
    ap.add_argument("--device", default="auto")
    ap.add_argument("--selftest", default="", help="跑一遍：如 v5turbo / v5dev")
    ap.add_argument("--gpt", default="default")
    ap.add_argument("--sovits", default="v5turbo")
    ap.add_argument("--ref-audio", default="")
    ap.add_argument("--prompt-text", default="")
    ap.add_argument("--prompt-lang", default="zh")
    ap.add_argument("--text", default="你好，这是 GPT-SoVITS v5 的自检。")
    ap.add_argument("--text-lang", default="zh")
    ap.add_argument("--out-dir", default="")
    args = ap.parse_args()

    models_root = args.models_root or os.environ.get("SOVITS_MODELS_ROOT") or os.path.join(
        os.path.dirname(os.path.dirname(os.path.dirname(HERE))), "models", "SoVITS")
    _setup_env(models_root)

    if not args.selftest:
        # 行协议：原始 stdout 归协议，其余 print 全赶去 stderr
        _PROTO = os.fdopen(os.dup(1), "w", encoding="utf-8", buffering=1)
        sys.stdout = sys.stderr

    from TTS_infer_pack.TTS import TTS, TTS_Config
    from process_ckpt import get_sovits_version_from_path_fast
    _TTS_MOD = (TTS, TTS_Config, get_sovits_version_from_path_fast)

    _RUNNER = Runner(models_root, args.device)

    if args.selftest:
        out_dir = args.out_dir or os.path.join(HERE, "out")
        os.makedirs(out_dir, exist_ok=True)
        _PROTO = sys.stdout
        load = _RUNNER.load(args.gpt, args.sovits, args.device, None)
        emit(dict(load, stage="load"))
        out = os.path.join(out_dir, "selftest_sovits.wav")
        res = _RUNNER.tts({
            "text": args.text,
            "text_lang": args.text_lang,
            "ref_audio_path": args.ref_audio,
            "prompt_text": args.prompt_text,
            "prompt_lang": args.prompt_lang,
            "out": out,
        })
        emit(res)
        return 0

    emit({"ok": True, "ready": True, "root": models_root, "device": _RUNNER.device})
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        try:
            req = json.loads(line)
        except Exception as e:  # noqa: BLE001
            emit({"ok": False, "error": "请求不是合法 JSON：%s" % e})
            continue
        if (req.get("op") or "").strip().lower() == "stop":
            emit({"ok": True, "stopped": True})
            break
        try:
            resp = handle(req)
        except Exception as e:  # noqa: BLE001
            resp = {"ok": False, "error": str(e), "trace": traceback.format_exc(limit=4)}
            log(resp["trace"])
        emit(resp)
    return 0


if __name__ == "__main__":
    sys.exit(main())
