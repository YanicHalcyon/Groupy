using Groupy.Interop;
using Groupy.Models;

namespace Groupy.Services;

/// <summary>
/// 重启后把持久化的窗口记录匹配回当前存活的顶层窗口。纯逻辑，便于测试。
/// </summary>
public static class WindowMatcher
{
    public static List<WindowEntry> Restore(IReadOnlyList<WindowEntry> saved, IReadOnlyList<WindowInfo> live)
    {
        var result = new List<WindowEntry>();
        if (saved.Count == 0 || live.Count == 0)
        {
            return result;
        }

        var usedLive = new bool[live.Count];
        var matched = new WindowInfo?[saved.Count];

        // 第一轮：可执行文件、窗口类、标题全部一致的强匹配先落位，避免同名多实例被错配。
        for (int i = 0; i < saved.Count; i++)
        {
            WindowEntry s = saved[i];
            if (string.IsNullOrEmpty(s.ExecutablePath))
            {
                continue;
            }

            for (int j = 0; j < live.Count; j++)
            {
                if (usedLive[j])
                {
                    continue;
                }

                WindowInfo candidate = live[j];
                if (SamePath(s.ExecutablePath, candidate.ExecutablePath)
                    && SameText(s.ClassName, candidate.ClassName)
                    && SameText(s.Title, candidate.Title))
                {
                    usedLive[j] = true;
                    matched[i] = candidate;
                    break;
                }
            }
        }

        // 第二轮：剩余记录按得分贪心匹配（同程序、标题已变化的情况）。
        for (int i = 0; i < saved.Count; i++)
        {
            if (matched[i] is not null)
            {
                continue;
            }

            int bestIndex = -1;
            int bestScore = 0;
            for (int j = 0; j < live.Count; j++)
            {
                if (usedLive[j])
                {
                    continue;
                }

                int score = Score(saved[i], live[j]);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = j;
                }
            }

            if (bestIndex >= 0)
            {
                usedLive[bestIndex] = true;
                matched[i] = live[bestIndex];
            }
        }

        // 按保存顺序输出，保持标签顺序。
        foreach (WindowInfo? window in matched)
        {
            if (window is not null)
            {
                result.Add(window.ToEntry());
            }
        }

        return result;
    }

    /// <summary>0 表示不匹配；分值越高越可信。</summary>
    public static int Score(WindowEntry saved, WindowInfo live)
    {
        if (live.Handle == IntPtr.Zero)
        {
            return 0;
        }

        bool savedHasPath = !string.IsNullOrEmpty(saved.ExecutablePath);
        bool liveHasPath = !string.IsNullOrEmpty(live.ExecutablePath);
        bool sameExe = savedHasPath && liveHasPath && SamePath(saved.ExecutablePath, live.ExecutablePath);
        bool sameProcess = !string.IsNullOrEmpty(saved.ProcessName)
            && string.Equals(saved.ProcessName, live.ProcessName, StringComparison.OrdinalIgnoreCase);
        if (!sameExe && !sameProcess)
        {
            return 0;
        }

        int score = sameExe ? 30 : 10;
        if (sameExe && sameProcess)
        {
            score += 5;
        }

        bool savedHasClass = !string.IsNullOrEmpty(saved.ClassName);
        if (savedHasClass && string.Equals(saved.ClassName, live.ClassName, StringComparison.OrdinalIgnoreCase))
        {
            score += 8;
        }
        else if (savedHasClass)
        {
            score -= 4;
        }

        if (!string.IsNullOrEmpty(saved.Title) && string.Equals(saved.Title, live.Title, StringComparison.Ordinal))
        {
            score += 20;
        }

        return Math.Max(score, 0);
    }

    private static bool SamePath(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool SameText(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);
}
