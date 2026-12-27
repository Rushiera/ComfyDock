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
2. **参考音频**：填 3~10 秒音频的完整路径；`参考文本` 填这段音频里说了什么；`参考语言` 选对
3. **合成文本**：填要说的文本 + `文本语言` + `切分`（长文用 cut5）
4. **开始合成** → 产物落 `out\sovits\sovits_<yyyyMMdd_HHmmss>_<权重名>.wav`；产物列表里点条目播放
5. 「停止引擎」结束常驻进程（把显存还回去）

### 参数说明

| 参数 | 默认 | 说明 |
|:--|:--|:--|
| `text` / `text_lang` | — / zh | 要合成的文本与语言（zh/en/ja/ko/yue/auto） |
| `ref_audio_path` | — | 参考音频路径（必须存在；长度 3~10 秒） |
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
| POST | `/api/sovits/config` | 改配置（非空字符串/非零数值覆盖） |
| POST | `/api/sovits/load` | 体 `{gpt, sovits}` 加载权重 |
| POST | `/api/sovits/tts` | 按当前配置跑一次合成 |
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
