# GPT-SoVITS v5（SoVITS）— 使用说明书

> 落点：`runtime/sovits/`（自持）、`ComfyUI/models/SoVITS/`（权重）、`out/sovits/`（产物）、`data/sovits-config.json`（配置）
> 入口：面板「本地生成」→「GPT-SoVITS」页签；CLI `ComfyDock.exe --sovits-selftest <case> ...`

## 一、它是什么

把 GPT-SoVITS v5（RVC-Boss/GPT-SoVITS 上游 `cuda_graph_accel_v5` 分支，MIT）的零样本语音克隆接进 ComfyDock：
给一段 3~10 秒参考音频 + 参考文本，再给要说的文本 → 出 48 kHz wav。

- **形态**：常驻 worker（`python_embeded` 跑 `runtime/sovits/sovits_worker.py`，stdin/stdout 行协议；不启 ComfyUI 服务、不开端口）
- **推理代码**：`runtime/sovits/GPT_SoVITS` + `runtime/sovits/tools`（自持；只改了 3 处路径为环境变量/参数）
- **不改上游语义**：所有模型路径由 worker 通过环境变量传入

## 二、模型落点（`ComfyUI\models\SoVITS\`）

| 子目录 | 内容 |
|:--|:--|
| `pretrained\s1v3.ckpt` | GPT 底模（t2s） |
| `pretrained\gsv-v5-pretrained\` | `s2Gv5turbo.pth`（4 步 · 默认）、`s2Gv5dev.pth`（32 步 + cfg 1.3）、`vocoder.pth` |
| `pretrained\chinese-hubert-base` · `chinese-roberta-wwm-ext-large` | 特征提取 / BERT |
| `pretrained\G2PWModel` | 中文多音字模型 |
| `pretrained\sv` | ERes2NetV2 说话人向量（版本判别用） |
| `pretrained\fast_langdetect` | 语种检测（`lid.176.bin`） |
| `pretrained\nltk_data` | `cmudict` + `averaged_perceptron_tagger`（英文前端需要） |
| `voices\GPT_weights\*.ckpt|*.pth` | 用户微调的 GPT 权重（放进去就会出现在面板下拉） |
| `voices\SoVITS_weights\*.pth|*.ckpt` | 用户微调的 SoVITS 权重（放进去就会出现在面板下拉） |

> 权重不入库；换机把 `models\SoVITS` 整目录搬走即可。旧 `raw\gpt-sovits` 整合包（14.45 GB）已软删进回收站。

## 三、面板用法

1. **模型**：GPT 权重（默认 `s1v3`）+ SoVITS 权重（`v5turbo` 默认 / `v5dev` 高质量）→ 点「加载模型」（首次起 worker 约 12~20 秒）
2. **参考音频**：填 3~10 秒音频的完整路径（Windows 右键「复制为路径」带双引号的写法可以直接贴——保存 / 合成时自动剥引号）；`参考文本` 填这段音频里说了什么；`参考语言` 选对
3. **合成文本**：填要说的文本 + `文本语言` + `切分`（长文用 cut5）
4. **开始合成** → 产物落 `out\sovits\sovits_<yyyyMMdd_HHmmss>_<权重名>.wav`；产物列表里点条目播放
5. 「停止引擎」结束常驻进程（把显存还回去）

**参考音频格式**：`libsndfile` 能解码的格式都行（wav / mp3 / flac / ogg / aiff / caf …）；**m4a / aac / wma 不支持**（先转 wav 或 mp3）。单声道或立体声（立体声自动平均成单声道）；采样率、位深任意（内部重采样）。时长 3~10 秒（含边界）。

### 参数说明

| 参数 | 默认 | 说明 |
|:--|:--|:--|
| `text` / `text_lang` | — / zh | 要合成的文本与语言（zh/en/ja/ko/yue/auto） |
| `ref_audio_path` | — | 参考音频路径（必须存在；长度 3~10 秒；首尾空白与包夹引号自动剥） |
| `prompt_text` / `prompt_lang` | — / zh | 参考音频对应的文本与语言（v3+ 版本**必须非空**） |
| `top_k` / `top_p` / `temperature` | 15 / 1.0 / 1.0 | 采样参数 |
| `speed_factor` | 1.0 | 语速倍率 |
| `repetition_penalty` | 1.35 | 重复惩罚 |
| `seed` | -1 | -1 随机；固定值可复现 |
| `text_split_method` | cut5 | cut0 不切 / cut1…cut5 |
| `use_cuda_graph` / `use_flash_attention` | true / true | v5 加速开关（缺 flash_attn 时自动回落） |

## 四、worker 协议（`runtime/sovits/sovits_worker.py`）

- stdin/stdout 每行一个 JSON；worker 把 `print` 全部改到 stderr（协议行独占 dup 出来的 stdout）
- `{"op":"ping"}` → `{"ok":true,"pong":true}`
- `{"op":"models"}` → gpt / sovits 权重清单
- `{"op":"load","gpt":"default","sovits":"v5turbo"}` → `{"ok":true,"version":"v5turbo",...}`
- `{"op":"tts","text":…,"text_lang":"zh","ref_audio_path":…,"prompt_text":…,"prompt_lang":"zh","out":…}` → `{"ok":true,"out":…,"seconds":…,"sample_rate":48000}`
- `{"op":"stop"}` → 退出
- 命令行：`--models-root` / `--device` / `--selftest <case>` / `--ref-audio` / `--prompt-text` / `--text` / `--out-dir`

## 五、HTTP 端点

| 方法 | 路径 | 说明 |
|:--|:--|:--|
| GET | `/api/sovits` | 快照（config / engine / job / gpt / sovits / checks / outputs） |
| GET | `/api/sovits/live` | 轻量轮询（engine + job） |
| POST | `/api/sovits/config` | 改配置（**只认正文里出现的字段**——部分提交不打回其它字段；路径去引号） |
| POST | `/api/sovits/load` | 体 `{gpt, sovits}` 加载权重 |
| POST | `/api/sovits/tts` | 合成（正文可空——空 / `{}` 用当前配置；带字段 = 只覆盖本次，见 §九） |
| POST | `/api/sovits/stop` | 停常驻引擎 |
| GET | `/api/sovits/audio?name=` | 取产物 wav |
| POST | `/api/sovits/open-out` | 打开 out\sovits |

## 六、CLI 自检

```
ComfyDock.exe --sovits-selftest v5turbo ^
  --sovits-sovits v5turbo --sovits-ref-audio <wav> ^
  --sovits-prompt-text "<参考文本>" --sovits-prompt-lang ja ^
  --sovits-text "<要合成的文本>" --sovits-text-lang zh ^
  --sovits-out <dir>
```

不走面板、不开端口，起一次 worker → 加载 → 合成 → 打印回执 JSON → 退出；退出码 0 / 2。

## 七、环境依赖（都装在 ComfyUI 的 `python_embeded` 里）

`--no-deps` 安装（防降级共享包）：`pypinyin wordsegment ffmpeg-python cn2an nltk inflect g2p_en jieba_fast split-lang fast_langdetect ToJyutping g2pk2 ko_pron opencc x_transformers ctranslate2 pyfiglet wmi torch_einops_utils assoc_scan einx frozendict robust_downloader proces fasttext-predict budoux langdetect jaraco-functools more-itertools typeguard`
- `fasttext-wheel` 在 numpy 2 下 `predict()` 失败 → 改用 `fasttext-predict`
- torchaudio 2.10 的 `load` 需 torchcodec → 已 patch 为 `soundfile` 优先
- `transformers` 保持 5.20.1（未按上游 `requirements` 降级）

## 八、排错

| 现象 | 首查 |
|:--|:--|
| `prompt_text cannot be empty when using SoVITS_V3` | 参考文本不能为空（v3/v4/v5 都要求） |
| `参考音频需在 3~10 秒` | 换 3~10 秒音频 |
| `Resource 'cmudict' not found` | `pretrained\nltk_data` 不在位 |
| `The fasttext module comes from the deprecated fasttext PyPI package` | 装 `fasttext-predict` 卸 `fasttext-wheel` |
| `TorchCodec is required` | 应走已 patch 的 `_load_audio_any`（soundfile） |
| 第一句无声 / 0.24 秒 | 参考文本与参考音频不匹配 → 换正确 transcript 的参考音频 |
| 加载慢 | 首次 ~12~20 秒（BERT/HuBERT/模型加载）；之后复用 |

## 九、对外 API（第三方调用）

- 地址：`http://127.0.0.1:8971`（只监听回环——本机其它程序可调）
- 一次调用 = 起引擎（若没起）+ 加载权重（若没加载 / 不是目标权重）+ 合成 + 落盘 `out\sovits\`；**同步返回**——短句 4~15 秒（首次含加载约 20~40 秒，长文本更久）
- 并发调用排队（同一时刻一条合成）；**请求字段不落盘、不改面板配置**

### POST /api/sovits/tts

正文（JSON，可空——空 / `{}` 用当前配置）；字段名 camelCase 与 snake_case 都认；缺省字段取自当前配置：

| 字段 | 说明 |
|:--|:--|
| `text` | 要合成的文本（必填，非空） |
| `textLang` / `text_lang` | 目标语言 zh / en / ja / ko / yue / auto |
| `refAudioPath` / `ref_audio_path` | 参考音频完整路径（可带 Windows 复制路径的双引号；3~10 秒） |
| `promptText` / `prompt_text` | 参考音频的文字（v3+ 必填，且要与音频内容一致） |
| `promptLang` / `prompt_lang` | 参考音频语言 |
| `gpt` / `sovits` | 权重 id（default / v5turbo / v5dev / voices 下的文件名） |
| `speedFactor` · `topK` · `topP` · `temperature` · `repetitionPenalty` · `seed` · `textSplitMethod` · `useCudaGraph` · `useFlashAttention` | 同 §三 参数说明 |

回执（HTTP 200；失败同形 `ok:false` + `message`）：

```json
{
  "ok": true,
  "message": "出声 3.6 秒",
  "file": "sovits_20261228_012202_v5turbo.wav",
  "url": "/api/sovits/audio?name=sovits_20261228_012202_v5turbo.wav",
  "audioSeconds": 3.56,
  "sampleRate": 48000,
  "ms": 14006,
  "job": { "...": "同面板 job" },
  "engine": { "...": "同面板 engine" }
}
```

取音频：`GET /api/sovits/audio?name=<file>`（wav 二进制）。

示例（PowerShell）：

```powershell
$body = @{
  text = "测试一下外部调用"
  textLang = "zh"
  refAudioPath = '"D:\Mau\WorkSpace\ComfyDock\out\ref\a.mp3"'
  promptText = "参考音频里说的话"
  promptLang = "ja"
} | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri http://127.0.0.1:8971/api/sovits/tts -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes($body))
```

相关端点：`POST /api/sovits/config`（改面板配置——出现哪几个字段改哪几个）· `POST /api/sovits/load`（`{gpt, sovits}`）· `POST /api/sovits/stop` · `GET /api/sovits`（快照）· `GET /api/sovits/live`。
