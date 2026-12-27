using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace ComfyDock.Sovits;

/// <summary>
/// SoVITS（GPT-SoVITS v5）自检 CLI——不经面板、不开端口，直接起常驻 worker 跑一遍（加载 + 合成一句）后打印结果。
/// <para>与面板端点同一内核（<see cref="SoVitsEngine"/>），只是入口不同；排错时先跑它。</para>
/// </summary>
public static class SoVitsCli
{
    /// <summary>跑一次自检。</summary>
    /// <param name="@case">走哪条（占位 / 版本标签，如 v5turbo）。</param>
    /// <param name="python">解释器。</param>
    /// <param name="script">worker 脚本。</param>
    /// <param name="modelsRoot">模型根。</param>
    /// <param name="gpt">GPT 权重 id（空 = default）。</param>
    /// <param name="sovits">SoVITS 权重 id（空 = v5turbo）。</param>
    /// <param name="refAudio">参考音频路径（必填）。</param>
    /// <param name="promptText">参考音频的文本。</param>
    /// <param name="promptLang">参考音频的语言。</param>
    /// <param name="text">要合成的文本（空 = 默认一句）。</param>
    /// <param name="textLang">目标文本语言。</param>
    /// <param name="outDir">产物目录。</param>
    /// <returns>进程退出码：0 全通过 / 2 有一项失败。</returns>
    public static async Task<int> RunAsync(
        string @case,
        string python,
        string script,
        string modelsRoot,
        string gpt,
        string sovits,
        string refAudio,
        string promptText,
        string promptLang,
        string text,
        string textLang,
        string outDir)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var options = new JsonSerializerOptions { WriteIndented = false };
        string dir = string.IsNullOrWhiteSpace(outDir)
            ? Path.Combine(AppContext.BaseDirectory, "out", "sovits")
            : outDir;
        Directory.CreateDirectory(dir);

        using var engine = new SoVitsEngine();
        engine.Prepare(python, script, modelsRoot, "auto");

        (bool started, string startMessage) = await engine.EnsureStartedAsync(CancellationToken.None)
            .ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new { ok = started, message = startMessage }, options));
        if (!started)
        {
            return 2;
        }

        string g = string.IsNullOrWhiteSpace(gpt) ? "default" : gpt;
        string s = string.IsNullOrWhiteSpace(sovits) ? "v5turbo" : sovits;
        (bool loaded, string loadMessage, string version) = await engine.LoadAsync(g, s, CancellationToken.None)
            .ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            ok = loaded,
            message = loadMessage,
            gpt = g,
            sovits = s,
            version,
        }, options));
        if (!loaded)
        {
            return 2;
        }

        string body = string.IsNullOrWhiteSpace(text) ? "你好，这是 GPT-SoVITS v5 的自检。" : text;
        string refPath = SoVitsService.NormalizePath(refAudio);
        string outPath = Path.Combine(dir, "selftest_sovits.wav");
        var req = new JsonObject
        {
            ["op"] = "tts",
            ["text"] = body,
            ["text_lang"] = string.IsNullOrWhiteSpace(textLang) ? "zh" : textLang,
            ["ref_audio_path"] = refPath,
            ["prompt_text"] = promptText ?? "",
            ["prompt_lang"] = string.IsNullOrWhiteSpace(promptLang) ? "zh" : promptLang,
            ["top_k"] = 15,
            ["top_p"] = 1.0,
            ["temperature"] = 1.0,
            ["text_split_method"] = "cut5",
            ["speed_factor"] = 1.0,
            ["seed"] = -1,
            ["repetition_penalty"] = 1.35,
            ["out"] = outPath,
        };

        (bool ok, string file, double seconds, int rate, string message) = await engine
            .TtsAsync(req, 1800000, CancellationToken.None).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            ok,
            op = "tts",
            message,
            outPath = file,
            audioSeconds = seconds,
            sampleRate = rate,
        }, options));
        if (!ok)
        {
            return 2;
        }

        engine.Stop();
        return 0;
    }
}
