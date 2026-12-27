using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace ComfyDock.Sovits;

/// <summary>
/// 本地生成（GPT-SoVITS v5）的持久化配置——合成参数 + 参考音频 + 这一路要用的路径
/// （落盘 <c>data\sovits-config.json</c>）。
/// </summary>
public sealed class SoVitsConfig
{
    /// <summary>解释器（默认 ComfyUI 的 python_embeded）。</summary>
    public string PythonPath { get; set; } = "";

    /// <summary>worker 脚本（随包 runtime\sovits\sovits_worker.py）。</summary>
    public string ScriptPath { get; set; } = "";

    /// <summary>模型根目录（ComfyUI\models\SoVITS）。</summary>
    public string ModelsRoot { get; set; } = "";

    /// <summary>推理设备（auto / cuda / cpu）。</summary>
    public string Device { get; set; } = "auto";

    /// <summary>GPT 权重 id（default = s1v3.ckpt；其余是 voices\GPT_weights 下的文件名）。</summary>
    public string Gpt { get; set; } = "default";

    /// <summary>SoVITS 权重 id（v5turbo / v5dev / voices\SoVITS_weights 下的文件名）。</summary>
    public string Sovits { get; set; } = "v5turbo";

    /// <summary>要合成的文本。</summary>
    public string Text { get; set; } = "你好，这是 GPT-SoVITS v5 的合成测试。";

    /// <summary>目标文本语言（zh / en / ja / ko / yue / auto …）。</summary>
    public string TextLang { get; set; } = "zh";

    /// <summary>参考音频的完整路径（零样本克隆的声源；必填）。</summary>
    public string RefAudioPath { get; set; } = "";

    /// <summary>参考音频对应的文字（prempt text）。</summary>
    public string PromptText { get; set; } = "";

    /// <summary>参考音频语言。</summary>
    public string PromptLang { get; set; } = "zh";

    /// <summary>top_k 采样。</summary>
    public int TopK { get; set; } = 15;

    /// <summary>top_p 采样。</summary>
    public double TopP { get; set; } = 1.0;

    /// <summary>温度。</summary>
    public double Temperature { get; set; } = 1.0;

    /// <summary>语速倍率。</summary>
    public double SpeedFactor { get; set; } = 1.0;

    /// <summary>重复惩罚。</summary>
    public double RepetitionPenalty { get; set; } = 1.35;

    /// <summary>随机种子（-1 = 随机）。</summary>
    public int Seed { get; set; } = -1;

    /// <summary>文本切分方式（cut0 … cut5）。</summary>
    public string TextSplitMethod { get; set; } = "cut5";

    /// <summary>是否用 cuda graph 加速（v5 分支支持）。</summary>
    public bool UseCudaGraph { get; set; } = true;

    /// <summary>是否用 FlashAttention（装了 flash_attn 才有效）。</summary>
    public bool UseFlashAttention { get; set; } = true;
}

/// <summary>一个权重下拉项（面板用）。</summary>
public sealed class SoVitsWeightItem
{
    /// <summary>id（传给 /api/sovits/load）。</summary>
    public string Id { get; set; } = "";

    /// <summary>显示名。</summary>
    public string Name { get; set; } = "";

    /// <summary>权重文件路径。</summary>
    public string Path { get; set; } = "";

    /// <summary>文件是否在位。</summary>
    public bool Exists { get; set; }

    /// <summary>权重体积（MB）。</summary>
    public double SizeMb { get; set; }
}

/// <summary>加载请求（面板 POST /api/sovits/load 的正文）。</summary>
public sealed class SoVitsLoadRequest
{
    /// <summary>GPT 权重 id。</summary>
    public string Gpt { get; set; } = "";

    /// <summary>SoVITS 权重 id。</summary>
    public string Sovits { get; set; } = "";
}

/// <summary>
/// 一次合成的覆盖请求（<c>POST /api/sovits/tts</c> 的正文；可空 = 全用当前配置）。
/// 带字段只覆盖本次调用——不落盘、不改面板配置；字段名兼容 camelCase 与 snake_case。
/// </summary>
public sealed class SoVitsTtsRequest
{
    /// <summary>要合成的文本。</summary>
    public string? Text { get; set; }

    /// <summary>目标文本语言（zh / en / ja / ko / yue / auto …）。</summary>
    public string? TextLang { get; set; }

    /// <summary>参考音频完整路径（可带引号——解析后统一规范化）。</summary>
    public string? RefAudioPath { get; set; }

    /// <summary>参考音频对应的文字（v3+ 必填）。</summary>
    public string? PromptText { get; set; }

    /// <summary>参考音频语言。</summary>
    public string? PromptLang { get; set; }

    /// <summary>GPT 权重 id（default = s1v3.ckpt）。</summary>
    public string? Gpt { get; set; }

    /// <summary>SoVITS 权重 id（v5turbo / v5dev / voices 下的文件名）。</summary>
    public string? Sovits { get; set; }

    /// <summary>top_k 采样。</summary>
    public int? TopK { get; set; }

    /// <summary>top_p 采样。</summary>
    public double? TopP { get; set; }

    /// <summary>温度。</summary>
    public double? Temperature { get; set; }

    /// <summary>语速倍率。</summary>
    public double? SpeedFactor { get; set; }

    /// <summary>重复惩罚。</summary>
    public double? RepetitionPenalty { get; set; }

    /// <summary>随机种子（-1 = 随机）。</summary>
    public int? Seed { get; set; }

    /// <summary>文本切分方式（cut0 … cut5）。</summary>
    public string? TextSplitMethod { get; set; }

    /// <summary>是否用 cuda graph 加速。</summary>
    public bool? UseCudaGraph { get; set; }

    /// <summary>是否用 FlashAttention。</summary>
    public bool? UseFlashAttention { get; set; }

    /// <summary>从 JSON 正文解析（字段名兼容 camelCase 与 snake_case；空正文返回 null）。</summary>
    /// <param name="body">JSON 正文。</param>
    /// <returns>请求；正文为空时返回 null。</returns>
    public static SoVitsTtsRequest? FromJson(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        JsonNode? node = JsonNode.Parse(body);
        if (node is not JsonObject obj)
        {
            return null;
        }

        return new SoVitsTtsRequest
        {
            Text = Str(obj, "text"),
            TextLang = Str(obj, "textLang", "text_lang"),
            RefAudioPath = Str(obj, "refAudioPath", "ref_audio_path"),
            PromptText = Str(obj, "promptText", "prompt_text"),
            PromptLang = Str(obj, "promptLang", "prompt_lang"),
            Gpt = Str(obj, "gpt"),
            Sovits = Str(obj, "sovits"),
            TopK = Int(obj, "topK", "top_k"),
            TopP = Dbl(obj, "topP", "top_p"),
            Temperature = Dbl(obj, "temperature"),
            SpeedFactor = Dbl(obj, "speedFactor", "speed_factor"),
            RepetitionPenalty = Dbl(obj, "repetitionPenalty", "repetition_penalty"),
            Seed = Int(obj, "seed"),
            TextSplitMethod = Str(obj, "textSplitMethod", "text_split_method"),
            UseCudaGraph = Bool(obj, "useCudaGraph", "use_cuda_graph"),
            UseFlashAttention = Bool(obj, "useFlashAttention", "use_flash_attention"),
        };
    }

    /// <summary>取字符串字段（按别名顺序命中即回）。</summary>
    /// <param name="obj">对象。</param>
    /// <param name="names">字段名别名。</param>
    /// <returns>值；缺失或类型不符给 null。</returns>
    internal static string? Str(JsonObject obj, params string[] names)
    {
        foreach (string name in names)
        {
            if (!obj.TryGetPropertyValue(name, out JsonNode? value) || value is null)
            {
                continue;
            }

            try
            {
                return value.GetValue<string>();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is FormatException)
            {
                continue;
            }
        }

        return null;
    }

    /// <summary>取整数字段。</summary>
    /// <param name="obj">对象。</param>
    /// <param name="names">字段名别名。</param>
    /// <returns>值；缺失或类型不符给 null。</returns>
    internal static int? Int(JsonObject obj, params string[] names)
    {
        double? value = Dbl(obj, names);
        return value.HasValue ? (int?)Math.Round(value.Value) : null;
    }

    /// <summary>取浮点字段。</summary>
    /// <param name="obj">对象。</param>
    /// <param name="names">字段名别名。</param>
    /// <returns>值；缺失或类型不符给 null。</returns>
    internal static double? Dbl(JsonObject obj, params string[] names)
    {
        foreach (string name in names)
        {
            if (!obj.TryGetPropertyValue(name, out JsonNode? value) || value is null)
            {
                continue;
            }

            try
            {
                return value.GetValue<double>();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is FormatException)
            {
                continue;
            }
        }

        return null;
    }

    /// <summary>取布尔字段。</summary>
    /// <param name="obj">对象。</param>
    /// <param name="names">字段名别名。</param>
    /// <returns>值；缺失或类型不符给 null。</returns>
    internal static bool? Bool(JsonObject obj, params string[] names)
    {
        foreach (string name in names)
        {
            if (!obj.TryGetPropertyValue(name, out JsonNode? value) || value is null)
            {
                continue;
            }

            try
            {
                return value.GetValue<bool>();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is FormatException)
            {
                continue;
            }
        }

        return null;
    }
}

/// <summary>一次合成任务的状态（面板轮询它）。</summary>
public sealed class SoVitsJobItem
{
    /// <summary>任务 id。</summary>
    public string Id { get; set; } = "";

    /// <summary>种类：tts。</summary>
    public string Kind { get; set; } = "tts";

    /// <summary>状态：idle / running / done / error。</summary>
    public string Status { get; set; } = "idle";

    /// <summary>产物文件名。</summary>
    public string File { get; set; } = "";

    /// <summary>音频秒数。</summary>
    public double AudioSeconds { get; set; }

    /// <summary>采样率。</summary>
    public int SampleRate { get; set; }

    /// <summary>耗时毫秒。</summary>
    public long Ms { get; set; }

    /// <summary>说明 / 失败原因。</summary>
    public string Message { get; set; } = "";

    /// <summary>完成时刻。</summary>
    public string At { get; set; } = "";
}

/// <summary>一条环境检查项（面板「环境与模型」逐条列）。</summary>
public sealed class SoVitsCheckItem
{
    /// <summary>检查项名。</summary>
    public string Name { get; set; } = "";

    /// <summary>是否在位。</summary>
    public bool Ok { get; set; }

    /// <summary>补充说明。</summary>
    public string Note { get; set; } = "";
}

/// <summary>
/// 本地生成板块（GPT-SoVITS v5）的服务面——模型清单 + 配置 + 常驻引擎投递 + 产物清单。
/// <para>与 VITS / RVC 同一形态：不启 ComfyUI 服务、不开端口，解释器 = ComfyUI 的 python_embeded。</para>
/// </summary>
public sealed class SoVitsService
{
    /// <summary>配置落盘路径。</summary>
    private readonly string _configPath;

    /// <summary>产物落点目录。</summary>
    private readonly string _outDir;

    /// <summary>状态锁。</summary>
    private readonly object _gate = new object();

    /// <summary>常驻引擎。</summary>
    private readonly SoVitsEngine _engine = new SoVitsEngine();

    /// <summary>合成串行闸——同一时刻只跑一条合成（外部 API 并发调用排队）。</summary>
    private readonly SemaphoreSlim _runGate = new SemaphoreSlim(1, 1);

    /// <summary>当前配置。</summary>
    private SoVitsConfig _config;

    /// <summary>当前任务状态。</summary>
    private SoVitsJobItem _job = new SoVitsJobItem();

    /// <summary>以选项构造。</summary>
    /// <param name="defaults">默认配置。</param>
    /// <param name="dataDir">数据目录。</param>
    /// <param name="outDir">产物目录（空 = exe 同级 out\sovits）。</param>
    public SoVitsService(SoVitsConfig defaults, string dataDir, string outDir)
    {
        _configPath = Path.Combine(dataDir, "sovits-config.json");
        _outDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.Combine(AppContext.BaseDirectory, "out", "sovits")
            : outDir;
        _config = LoadConfig(defaults);
        ApplyEnginePaths();
    }

    /// <summary>产物落点目录。</summary>
    public string OutDir => _outDir;

    /// <summary>常驻引擎状态。</summary>
    public SoVitsEngineState Engine => _engine.State;

    /// <summary>当前任务状态（拷贝）。</summary>
    /// <returns>任务状态副本。</returns>
    public SoVitsJobItem Job()
    {
        lock (_gate)
        {
            return new SoVitsJobItem
            {
                Id = _job.Id,
                Kind = _job.Kind,
                Status = _job.Status,
                File = _job.File,
                AudioSeconds = _job.AudioSeconds,
                SampleRate = _job.SampleRate,
                Ms = _job.Ms,
                Message = _job.Message,
                At = _job.At,
            };
        }
    }

    /// <summary>面板快照——配置 + 引擎 + 模型清单 + 环境检查 + 产物。</summary>
    /// <returns>匿名对象（JSON 序列化后给面板）。</returns>
    public object Snapshot()
    {
        SoVitsConfig cfg;
        lock (_gate)
        {
            cfg = CloneConfig(_config);
        }

        return new
        {
            config = cfg,
            engine = _engine.State,
            job = Job(),
            gpt = ListGpt(),
            sovits = ListSovits(),
            checks = CheckEnv(),
            outputs = ListOutputs(),
        };
    }

    /// <summary>
    /// 规范化路径输入——去掉首尾空白，并剥掉 Windows「复制为路径」带上的包夹引号
    /// （<c>"D:\x\a.mp3"</c> → <c>D:\x\a.mp3</c>）。
    /// </summary>
    /// <param name="raw">原始输入。</param>
    /// <returns>规范化后的路径（空输入给空串）。</returns>
    public static string NormalizePath(string? raw)
    {
        string s = (raw ?? "").Trim();
        s = s.Trim('"', '“', '”').Trim();
        while (s.Length >= 2 && s[0] == '\'' && s[s.Length - 1] == '\'')
        {
            s = s.Substring(1, s.Length - 2).Trim();
        }

        return s;
    }

    /// <summary>
    /// 按 JSON 正文改配置——只认正文里出现的字段（缺省字段保持原值，部分提交不会把别的字段打回默认）；
    /// 路径字段去首尾空白与包夹引号；字符串 / 数值字段空值或非正值不覆盖（<c>text</c> / <c>refAudioPath</c> / <c>promptText</c> 出现即覆盖，允许清空）。
    /// </summary>
    /// <param name="next">请求正文（JSON 对象）。</param>
    /// <returns>保存后的配置副本。</returns>
    public SoVitsConfig UpdateConfig(JsonObject next)
    {
        lock (_gate)
        {
            string? pythonPath = SoVitsTtsRequest.Str(next, "pythonPath", "python_path");
            if (pythonPath != null)
            {
                string p = NormalizePath(pythonPath);
                if (p.Length > 0)
                {
                    _config.PythonPath = p;
                }
            }

            string? scriptPath = SoVitsTtsRequest.Str(next, "scriptPath", "script_path");
            if (scriptPath != null)
            {
                string p = NormalizePath(scriptPath);
                if (p.Length > 0)
                {
                    _config.ScriptPath = p;
                }
            }

            string? modelsRoot = SoVitsTtsRequest.Str(next, "modelsRoot", "models_root");
            if (modelsRoot != null)
            {
                string p = NormalizePath(modelsRoot);
                if (p.Length > 0)
                {
                    _config.ModelsRoot = p;
                }
            }

            string? device = SoVitsTtsRequest.Str(next, "device");
            if (!string.IsNullOrWhiteSpace(device))
            {
                _config.Device = device;
            }

            string? gpt = SoVitsTtsRequest.Str(next, "gpt");
            if (!string.IsNullOrWhiteSpace(gpt))
            {
                _config.Gpt = gpt;
            }

            string? sovits = SoVitsTtsRequest.Str(next, "sovits");
            if (!string.IsNullOrWhiteSpace(sovits))
            {
                _config.Sovits = sovits;
            }

            string? text = SoVitsTtsRequest.Str(next, "text");
            if (text != null)
            {
                _config.Text = text;
            }

            string? textLang = SoVitsTtsRequest.Str(next, "textLang", "text_lang");
            if (!string.IsNullOrWhiteSpace(textLang))
            {
                _config.TextLang = textLang;
            }

            string? refAudioPath = SoVitsTtsRequest.Str(next, "refAudioPath", "ref_audio_path");
            if (refAudioPath != null)
            {
                _config.RefAudioPath = NormalizePath(refAudioPath);
            }

            string? promptText = SoVitsTtsRequest.Str(next, "promptText", "prompt_text");
            if (promptText != null)
            {
                _config.PromptText = promptText;
            }

            string? promptLang = SoVitsTtsRequest.Str(next, "promptLang", "prompt_lang");
            if (!string.IsNullOrWhiteSpace(promptLang))
            {
                _config.PromptLang = promptLang;
            }

            double? topK = SoVitsTtsRequest.Dbl(next, "topK", "top_k");
            if (topK is double topKValue && topKValue > 0)
            {
                _config.TopK = (int)Math.Round(topKValue);
            }

            double? topP = SoVitsTtsRequest.Dbl(next, "topP", "top_p");
            if (topP is double topPValue && topPValue > 0)
            {
                _config.TopP = topPValue;
            }

            double? temperature = SoVitsTtsRequest.Dbl(next, "temperature");
            if (temperature is double temperatureValue && temperatureValue > 0)
            {
                _config.Temperature = temperatureValue;
            }

            double? speedFactor = SoVitsTtsRequest.Dbl(next, "speedFactor", "speed_factor");
            if (speedFactor is double speedValue && speedValue > 0)
            {
                _config.SpeedFactor = speedValue;
            }

            double? repetitionPenalty = SoVitsTtsRequest.Dbl(next, "repetitionPenalty", "repetition_penalty");
            if (repetitionPenalty is double penaltyValue && penaltyValue > 0)
            {
                _config.RepetitionPenalty = penaltyValue;
            }

            double? seed = SoVitsTtsRequest.Dbl(next, "seed");
            if (seed is double seedValue)
            {
                _config.Seed = (int)Math.Round(seedValue);
            }

            string? textSplitMethod = SoVitsTtsRequest.Str(next, "textSplitMethod", "text_split_method");
            if (!string.IsNullOrWhiteSpace(textSplitMethod))
            {
                _config.TextSplitMethod = textSplitMethod;
            }

            bool? useCudaGraph = SoVitsTtsRequest.Bool(next, "useCudaGraph", "use_cuda_graph");
            if (useCudaGraph is bool cudaGraphValue)
            {
                _config.UseCudaGraph = cudaGraphValue;
            }

            bool? useFlashAttention = SoVitsTtsRequest.Bool(next, "useFlashAttention", "use_flash_attention");
            if (useFlashAttention is bool flashAttentionValue)
            {
                _config.UseFlashAttention = flashAttentionValue;
            }
        }

        SaveConfig();
        ApplyEnginePaths();
        lock (_gate)
        {
            return CloneConfig(_config);
        }
    }

    /// <summary>加载权重（GPT + SoVITS）。</summary>
    /// <param name="gpt">GPT 权重 id（空 = 用当前配置）。</param>
    /// <param name="sovits">SoVITS 权重 id（空 = 用当前配置）。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>(是否成功, 说明)。</returns>
    public async Task<(bool Ok, string Message)> LoadAsync(string gpt, string sovits, CancellationToken ct)
    {
        string g;
        string s;
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(gpt))
            {
                _config.Gpt = gpt;
            }

            if (!string.IsNullOrWhiteSpace(sovits))
            {
                _config.Sovits = sovits;
            }

            g = _config.Gpt;
            s = _config.Sovits;
        }

        SaveConfig();
        (bool ok, string message, string _) = await _engine.LoadAsync(g, s, ct).ConfigureAwait(false);
        SetJob("load", ok ? "done" : "error", "", message, 0, 0, 0);
        return (ok, message);
    }

    /// <summary>按当前配置跑一次合成（产出 <c>out\sovits\sovits_&lt;时间戳&gt;_&lt;sovits&gt;.wav</c>）。</summary>
    /// <param name="ct">取消令牌。</param>
    /// <returns>(是否成功, 说明)。</returns>
    public Task<(bool Ok, string Message)> TtsAsync(CancellationToken ct)
    {
        return TtsAsync(null, ct);
    }

    /// <summary>
    /// 跑一次合成——请求里带字段则只覆盖本次（不落盘、不改面板配置）；权重没加载或不是目标权重时先自动加载；
    /// 同一时刻只跑一条合成（外部 API 并发调用排队）。
    /// </summary>
    /// <param name="request">本次覆盖请求（null = 全用当前配置）。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>(是否成功, 说明)。</returns>
    public async Task<(bool Ok, string Message)> TtsAsync(SoVitsTtsRequest? request, CancellationToken ct)
    {
        SoVitsConfig cfg;
        lock (_gate)
        {
            cfg = CloneConfig(_config);
        }

        if (request is not null)
        {
            if (request.Text != null)
            {
                cfg.Text = request.Text;
            }

            if (!string.IsNullOrWhiteSpace(request.TextLang))
            {
                cfg.TextLang = request.TextLang;
            }

            if (request.RefAudioPath != null)
            {
                cfg.RefAudioPath = request.RefAudioPath;
            }

            if (request.PromptText != null)
            {
                cfg.PromptText = request.PromptText;
            }

            if (!string.IsNullOrWhiteSpace(request.PromptLang))
            {
                cfg.PromptLang = request.PromptLang;
            }

            if (!string.IsNullOrWhiteSpace(request.Gpt))
            {
                cfg.Gpt = request.Gpt;
            }

            if (!string.IsNullOrWhiteSpace(request.Sovits))
            {
                cfg.Sovits = request.Sovits;
            }

            if (request.TopK is int topK && topK > 0)
            {
                cfg.TopK = topK;
            }

            if (request.TopP is double topP && topP > 0)
            {
                cfg.TopP = topP;
            }

            if (request.Temperature is double temperature && temperature > 0)
            {
                cfg.Temperature = temperature;
            }

            if (request.SpeedFactor is double speedFactor && speedFactor > 0)
            {
                cfg.SpeedFactor = speedFactor;
            }

            if (request.RepetitionPenalty is double penalty && penalty > 0)
            {
                cfg.RepetitionPenalty = penalty;
            }

            if (request.Seed is int seed)
            {
                cfg.Seed = seed;
            }

            if (!string.IsNullOrWhiteSpace(request.TextSplitMethod))
            {
                cfg.TextSplitMethod = request.TextSplitMethod;
            }

            if (request.UseCudaGraph is bool useCudaGraph)
            {
                cfg.UseCudaGraph = useCudaGraph;
            }

            if (request.UseFlashAttention is bool useFlashAttention)
            {
                cfg.UseFlashAttention = useFlashAttention;
            }
        }

        cfg.RefAudioPath = NormalizePath(cfg.RefAudioPath);

        if (string.IsNullOrWhiteSpace(cfg.Text))
        {
            const string err = "合成文本为空";
            SetJob("tts", "error", "", err, 0, 0, 0);
            return (false, err);
        }

        if (string.IsNullOrWhiteSpace(cfg.RefAudioPath))
        {
            const string err = "先填参考音频路径（GPT-SoVITS 零样本克隆必需）";
            SetJob("tts", "error", "", err, 0, 0, 0);
            return (false, err);
        }

        if (!File.Exists(cfg.RefAudioPath))
        {
            string err = "参考音频不存在：" + cfg.RefAudioPath;
            SetJob("tts", "error", "", err, 0, 0, 0);
            return (false, err);
        }

        if (string.IsNullOrWhiteSpace(cfg.PromptText))
        {
            const string err = "参考文本不能为空（v3+ 必填，且要与参考音频内容一致）";
            SetJob("tts", "error", "", err, 0, 0, 0);
            return (false, err);
        }

        await _runGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // 权重没加载（或不是目标权重）→ 先加载（首次约十几到二十秒）
            SoVitsEngineState engineState = _engine.State;
            if (!engineState.Alive || engineState.Version.Length == 0
                || engineState.Gpt != cfg.Gpt || engineState.Sovits != cfg.Sovits)
            {
                SetJob("load", "running", "", "加载权重 " + cfg.Gpt + " / " + cfg.Sovits + " …", 0, 0, 0);
                (bool loaded, string loadMessage, string _) = await _engine
                    .LoadAsync(cfg.Gpt, cfg.Sovits, ct).ConfigureAwait(false);
                if (!loaded)
                {
                    SetJob("tts", "error", "", "加载权重失败：" + loadMessage, 0, 0, 0);
                    return (false, "加载权重失败：" + loadMessage);
                }
            }

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string stem = "sovits_" + stamp + "_" + Sanitize(cfg.Sovits);
            string file = stem + ".wav";
            string outPath = Path.Combine(_outDir, file);
            int bump = 1;
            while (File.Exists(outPath))
            {
                file = stem + "_" + bump + ".wav";
                outPath = Path.Combine(_outDir, file);
                bump++;
            }

            try
            {
                Directory.CreateDirectory(_outDir);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                SetJob("tts", "error", "", "建产物目录失败：" + ex.Message, 0, 0, 0);
                return (false, "建产物目录失败：" + ex.Message);
            }

            SetJob("tts", "running", file, "合成中…", 0, 0, 0);
            var req = new JsonObject
            {
                ["op"] = "tts",
                ["text"] = cfg.Text,
                ["text_lang"] = cfg.TextLang,
                ["ref_audio_path"] = cfg.RefAudioPath,
                ["prompt_text"] = cfg.PromptText,
                ["prompt_lang"] = cfg.PromptLang,
                ["top_k"] = cfg.TopK,
                ["top_p"] = cfg.TopP,
                ["temperature"] = cfg.Temperature,
                ["text_split_method"] = cfg.TextSplitMethod,
                ["speed_factor"] = cfg.SpeedFactor,
                ["seed"] = cfg.Seed,
                ["repetition_penalty"] = cfg.RepetitionPenalty,
                ["use_cuda_graph"] = cfg.UseCudaGraph,
                ["use_flash_attention"] = cfg.UseFlashAttention,
                ["out"] = outPath,
            };

            var watch = System.Diagnostics.Stopwatch.StartNew();
            (bool ok, string fileOut, double seconds, int rate, string message) = await _engine
                .TtsAsync(req, 1800000, ct).ConfigureAwait(false);
            watch.Stop();
            if (!ok)
            {
                SetJob("tts", "error", _job.File, message, 0, 0, watch.ElapsedMilliseconds);
                return (false, message);
            }

            string name = Path.GetFileName(fileOut);
            SetJob("tts", "done", name, message, seconds, rate, watch.ElapsedMilliseconds);
            return (true, message);
        }
        finally
        {
            _runGate.Release();
        }
    }

    /// <summary>停掉常驻引擎（把显存还回去）。</summary>
    /// <returns>说明。</returns>
    public string Stop()
    {
        _engine.Stop();
        return "引擎已停止";
    }

    /// <summary>产物目录里的音频清单（新→旧，最多 30 条）。</summary>
    /// <returns>文件名列表。</returns>
    public List<string> ListOutputs()
    {
        var list = new List<string>();
        if (!Directory.Exists(_outDir))
        {
            return list;
        }

        try
        {
            var info = new DirectoryInfo(_outDir);
            foreach (FileInfo file in info.GetFiles("*.wav").OrderByDescending(f => f.LastWriteTimeUtc).Take(30))
            {
                list.Add(file.Name);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return list;
        }

        return list;
    }

    /// <summary>产物音频的完整路径（面板播放用）。</summary>
    /// <param name="name">文件名。</param>
    /// <returns>完整路径（空 = 非法名 / 不存在）。</returns>
    public string OutputPath(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '/', '\\' }) >= 0)
        {
            return "";
        }

        string path = Path.Combine(_outDir, name);
        return File.Exists(path) ? path : "";
    }

    /// <summary>GPT 权重清单（default + voices\GPT_weights 下的 .ckpt/.pth）。</summary>
    /// <returns>权重条目。</returns>
    public List<SoVitsWeightItem> ListGpt()
    {
        string root;
        lock (_gate)
        {
            root = _config.ModelsRoot;
        }

        var list = new List<SoVitsWeightItem>();
        string def = Path.Combine(root, "pretrained", "s1v3.ckpt");
        list.Add(WeightItem("default", "s1v3（默认底模）", def));
        string folder = Path.Combine(root, "voices", "GPT_weights");
        foreach (SoVitsWeightItem item in ScanFolder(folder, new[] { "*.ckpt", "*.pth" }))
        {
            list.Add(item);
        }

        return list;
    }

    /// <summary>SoVITS 权重清单（v5turbo / v5dev + voices\SoVITS_weights 下的 .pth/.ckpt）。</summary>
    /// <returns>权重条目。</returns>
    public List<SoVitsWeightItem> ListSovits()
    {
        string root;
        lock (_gate)
        {
            root = _config.ModelsRoot;
        }

        var list = new List<SoVitsWeightItem>
        {
            WeightItem("v5turbo", "v5turbo · 4 步（默认）", Path.Combine(root, "pretrained", "gsv-v5-pretrained", "s2Gv5turbo.pth")),
            WeightItem("v5dev", "v5dev · 32 步", Path.Combine(root, "pretrained", "gsv-v5-pretrained", "s2Gv5dev.pth")),
        };
        string folder = Path.Combine(root, "voices", "SoVITS_weights");
        foreach (SoVitsWeightItem item in ScanFolder(folder, new[] { "*.pth", "*.ckpt" }))
        {
            list.Add(item);
        }

        return list;
    }

    /// <summary>环境检查（逐条看磁盘，不启动进程）。</summary>
    /// <returns>检查项列表。</returns>
    public List<SoVitsCheckItem> CheckEnv()
    {
        SoVitsConfig cfg;
        lock (_gate)
        {
            cfg = CloneConfig(_config);
        }

        string root = cfg.ModelsRoot;
        string pre = Path.Combine(root, "pretrained");
        var list = new List<SoVitsCheckItem>
        {
            Check("解释器", cfg.PythonPath, File.Exists(cfg.PythonPath), cfg.PythonPath),
            Check("worker 脚本", cfg.ScriptPath, File.Exists(cfg.ScriptPath), cfg.ScriptPath),
            Check("模型根", root, Directory.Exists(root), root),
            Check("s1v3.ckpt（GPT 底模）", Path.Combine(pre, "s1v3.ckpt"), File.Exists(Path.Combine(pre, "s1v3.ckpt")), ""),
            Check("v5turbo 权重", Path.Combine(pre, "gsv-v5-pretrained", "s2Gv5turbo.pth"), File.Exists(Path.Combine(pre, "gsv-v5-pretrained", "s2Gv5turbo.pth")), ""),
            Check("v5dev 权重", Path.Combine(pre, "gsv-v5-pretrained", "s2Gv5dev.pth"), File.Exists(Path.Combine(pre, "gsv-v5-pretrained", "s2Gv5dev.pth")), ""),
            Check("vocoder.pth", Path.Combine(pre, "gsv-v5-pretrained", "vocoder.pth"), File.Exists(Path.Combine(pre, "gsv-v5-pretrained", "vocoder.pth")), ""),
            Check("chinese-hubert-base", Path.Combine(pre, "chinese-hubert-base"), Directory.Exists(Path.Combine(pre, "chinese-hubert-base")), ""),
            Check("chinese-roberta-wwm-ext-large", Path.Combine(pre, "chinese-roberta-wwm-ext-large"), Directory.Exists(Path.Combine(pre, "chinese-roberta-wwm-ext-large")), ""),
            Check("G2PWModel", Path.Combine(pre, "G2PWModel"), Directory.Exists(Path.Combine(pre, "G2PWModel")), ""),
        };
        return list;
    }

    /// <summary>把配置里的路径推给常驻引擎（参数没变就什么都不做）。</summary>
    private void ApplyEnginePaths()
    {
        SoVitsConfig cfg;
        lock (_gate)
        {
            cfg = CloneConfig(_config);
        }

        _engine.Prepare(cfg.PythonPath, cfg.ScriptPath, cfg.ModelsRoot, cfg.Device);
    }

    /// <summary>更新任务状态。</summary>
    /// <param name="kind">种类。</param>
    /// <param name="status">状态。</param>
    /// <param name="file">产物文件名。</param>
    /// <param name="message">说明。</param>
    /// <param name="seconds">音频秒数。</param>
    /// <param name="rate">采样率。</param>
    /// <param name="ms">耗时毫秒。</param>
    private void SetJob(string kind, string status, string file, string message, double seconds, int rate, long ms)
    {
        lock (_gate)
        {
            _job = new SoVitsJobItem
            {
                Id = DateTime.Now.ToString("yyyyMMddHHmmss"),
                Kind = kind,
                Status = status,
                File = file ?? "",
                Message = message ?? "",
                AudioSeconds = seconds,
                SampleRate = rate,
                Ms = ms,
                At = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            };
        }
    }

    /// <summary>读配置（坏文件回落默认值，不阻断启动）。</summary>
    /// <param name="defaults">默认值。</param>
    /// <returns>配置。</returns>
    private SoVitsConfig LoadConfig(SoVitsConfig defaults)
    {
        if (!File.Exists(_configPath))
        {
            return defaults;
        }

        try
        {
            string text = File.ReadAllText(_configPath, Encoding.UTF8);
            SoVitsConfig? loaded = JsonSerializer.Deserialize<SoVitsConfig>(text, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            });
            if (loaded is null)
            {
                return defaults;
            }

            if (string.IsNullOrWhiteSpace(loaded.PythonPath))
            {
                loaded.PythonPath = defaults.PythonPath;
            }
            else
            {
                loaded.PythonPath = NormalizePath(loaded.PythonPath);
            }

            if (string.IsNullOrWhiteSpace(loaded.ScriptPath))
            {
                loaded.ScriptPath = defaults.ScriptPath;
            }
            else
            {
                loaded.ScriptPath = NormalizePath(loaded.ScriptPath);
            }

            if (string.IsNullOrWhiteSpace(loaded.ModelsRoot))
            {
                loaded.ModelsRoot = defaults.ModelsRoot;
            }
            else
            {
                loaded.ModelsRoot = NormalizePath(loaded.ModelsRoot);
            }

            loaded.RefAudioPath = NormalizePath(loaded.RefAudioPath);

            if (string.IsNullOrWhiteSpace(loaded.Device))
            {
                loaded.Device = defaults.Device;
            }

            if (string.IsNullOrWhiteSpace(loaded.Gpt))
            {
                loaded.Gpt = defaults.Gpt;
            }

            if (string.IsNullOrWhiteSpace(loaded.Sovits))
            {
                loaded.Sovits = defaults.Sovits;
            }

            if (string.IsNullOrWhiteSpace(loaded.TextLang))
            {
                loaded.TextLang = defaults.TextLang;
            }

            if (string.IsNullOrWhiteSpace(loaded.PromptLang))
            {
                loaded.PromptLang = defaults.PromptLang;
            }

            if (string.IsNullOrWhiteSpace(loaded.TextSplitMethod))
            {
                loaded.TextSplitMethod = defaults.TextSplitMethod;
            }

            return loaded;
        }
        catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
        {
            return defaults;
        }
    }

    /// <summary>落盘配置（原子替换）。</summary>
    private void SaveConfig()
    {
        try
        {
            string dir = Path.GetDirectoryName(_configPath) ?? ".";
            Directory.CreateDirectory(dir);
            string tmp = _configPath + ".tmp";
            lock (_gate)
            {
                File.WriteAllText(tmp, JsonSerializer.Serialize(_config, new JsonSerializerOptions
                {
                    WriteIndented = true,
                }), new UTF8Encoding(false));
            }

            File.Move(tmp, _configPath, true);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Console.Error.WriteLine("[sovits] 配置写盘失败：" + ex.Message);
        }
    }

    /// <summary>配置拷贝。</summary>
    /// <param name="src">源。</param>
    /// <returns>拷贝。</returns>
    private static SoVitsConfig CloneConfig(SoVitsConfig src)
    {
        return new SoVitsConfig
        {
            PythonPath = src.PythonPath,
            ScriptPath = src.ScriptPath,
            ModelsRoot = src.ModelsRoot,
            Device = src.Device,
            Gpt = src.Gpt,
            Sovits = src.Sovits,
            Text = src.Text,
            TextLang = src.TextLang,
            RefAudioPath = src.RefAudioPath,
            PromptText = src.PromptText,
            PromptLang = src.PromptLang,
            TopK = src.TopK,
            TopP = src.TopP,
            Temperature = src.Temperature,
            SpeedFactor = src.SpeedFactor,
            RepetitionPenalty = src.RepetitionPenalty,
            Seed = src.Seed,
            TextSplitMethod = src.TextSplitMethod,
            UseCudaGraph = src.UseCudaGraph,
            UseFlashAttention = src.UseFlashAttention,
        };
    }

    /// <summary>构造一条权重下拉项。</summary>
    /// <param name="id">id。</param>
    /// <param name="name">显示名。</param>
    /// <param name="path">路径。</param>
    /// <returns>条目。</returns>
    private static SoVitsWeightItem WeightItem(string id, string name, string path)
    {
        bool exists = File.Exists(path);
        double mb = 0;
        if (exists)
        {
            try
            {
                mb = Math.Round(new FileInfo(path).Length / 1048576.0, 1);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                mb = 0;
            }
        }

        return new SoVitsWeightItem { Id = id, Name = name, Path = path, Exists = exists, SizeMb = mb };
    }

    /// <summary>扫一个目录的权重文件。</summary>
    /// <param name="folder">目录。</param>
    /// <param name="patterns">通配符。</param>
    /// <returns>条目。</returns>
    private static List<SoVitsWeightItem> ScanFolder(string folder, string[] patterns)
    {
        var list = new List<SoVitsWeightItem>();
        if (!Directory.Exists(folder))
        {
            return list;
        }

        try
        {
            var files = new List<string>();
            foreach (string pattern in patterns)
            {
                files.AddRange(Directory.GetFiles(folder, pattern));
            }

            foreach (string path in files.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (list.Any(x => x.Id == name))
                {
                    continue;
                }

                double mb = 0;
                try
                {
                    mb = Math.Round(new FileInfo(path).Length / 1048576.0, 1);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    mb = 0;
                }

                list.Add(new SoVitsWeightItem { Id = name, Name = name, Path = path, Exists = true, SizeMb = mb });
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return list;
        }

        return list;
    }

    /// <summary>构造一条环境检查项。</summary>
    /// <param name="name">名。</param>
    /// <param name="path">路径。</param>
    /// <param name="ok">是否在位。</param>
    /// <param name="note">说明。</param>
    /// <returns>检查项。</returns>
    private static SoVitsCheckItem Check(string name, string path, bool ok, string note)
    {
        return new SoVitsCheckItem
        {
            Name = name,
            Ok = ok,
            Note = note.Length > 0 ? note : path,
        };
    }

    /// <summary>文件名安全化。</summary>
    /// <param name="name">名。</param>
    /// <returns>安全名。</returns>
    private static string Sanitize(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "model";
        }

        char[] bad = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder();
        foreach (char c in name)
        {
            sb.Append(Array.IndexOf(bad, c) >= 0 || c == ' ' ? '_' : c);
        }

        return sb.ToString();
    }
}
