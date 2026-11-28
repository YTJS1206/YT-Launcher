namespace YTLauncher.Core.Services;

public sealed record CrashAnalysis(bool IsProblem, string Summary, string? Advice = null, string? MatchedLine = null);

/// <summary>
/// 游戏退出后的诊断：先看退出码，再扫日志里的典型错误，
/// 给出人话结论。规则表可以随遇到的情况继续补。
/// </summary>
public static class CrashAnalyzer
{
    private sealed record Rule(string Pattern, string Summary, string Advice);

    private static readonly Rule[] Rules =
    {
        new("OutOfMemoryError",
            "内存不足，游戏在申请内存时崩溃",
            "把最大内存调大（比如 4096 MB），或减少模组/降低视距。注意别超过物理内存的 60%。"),

        new("UnsupportedClassVersionError",
            "Java 版本太低，游戏需要的版本比当前高",
            "换用更高版本的 Java：1.17+ 用 17，1.20.5+ 用 21，26.x 用 25。"),

        new("NoClassDefFoundError",
            "缺少类文件，通常是库没下载全或 classpath 不对",
            "删除该版本目录重新下载，或检查是否误删了 libraries 里的文件。"),

        new("ClassNotFoundException",
            "找不到启动主类，版本文件可能不完整",
            "重新下载该版本；如果是模组端，检查加载器是否装对。"),

        new("A fatal error has been detected by the Java Runtime Environment",
            "JVM 自身崩溃（通常是驱动或内存问题）",
            "更新显卡驱动；把 -Xmx 调小；删除该版本目录下的 hs_err_pid*.log 后再试。"),

        new("Pixel format not accelerated",
            "显卡不支持所需的 OpenGL 模式",
            "更新显卡驱动，或在显卡控制面板里为 java.exe 指定高性能显卡。"),

        new("Failed to create window",
            "创建游戏窗口失败",
            "检查分辨率设置是否超出显示器支持范围，或关闭全屏再试。"),

        new("ModResolutionException",
            "模组依赖冲突，加载器拒绝启动",
            "按日志提示禁用冲突的模组，或补齐缺失的前置模组。"),

        new("Missing or unsupported mandatory dependencies",
            "模组缺少必需的前置",
            "把日志里列出的前置模组装上，版本要匹配。"),

        new("Duplicate mods",
            "同一个模组装了多个版本",
            "在 mods 目录里只保留一个版本。"),

        new("java.lang.VerifyError",
            "字节码校验失败，常见于 Java 版本与游戏不匹配",
            "换用与游戏版本匹配的 Java。"),

        new("The game crashed whilst",
            "游戏自身崩溃（Minecraft 崩溃报告）",
            "查看 crash-reports 目录里的报告，通常是某个模组或资源包导致。"),

        new("Could not find or load main class",
            "启动参数里的主类找不到",
            "版本 json 可能损坏，删掉该版本重新下载。"),
    };

    public static CrashAnalysis Analyze(int exitCode, IReadOnlyList<string> logLines)
    {
        if (exitCode == 0)
            return new CrashAnalysis(false, "游戏正常退出");

        // 从后往前找，最后出现的错误通常最接近根因
        for (var i = logLines.Count - 1; i >= 0; i--)
        {
            var line = logLines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;

            foreach (var rule in Rules)
            {
                if (line.Contains(rule.Pattern, StringComparison.OrdinalIgnoreCase))
                    return new CrashAnalysis(true, rule.Summary, rule.Advice, line.Trim());
            }
        }

        return exitCode switch
        {
            1 => new CrashAnalysis(true, "游戏异常退出（退出码 1）",
                "日志末尾通常会说明原因；如果是模组端，先试着禁用最近安装的模组。"),
            -1 => new CrashAnalysis(true, "游戏被强制结束",
                "可能是手动关闭或被系统终止，一般不影响下次启动。"),
            _ => new CrashAnalysis(true, $"游戏异常退出（退出码 {exitCode}）",
                "把日志末尾 30 行贴到社区或问 AI，通常能定位到具体模组或 Java 问题。")
        };
    }
}
