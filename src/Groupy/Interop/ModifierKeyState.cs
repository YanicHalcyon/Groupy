using Groupy.Models;

namespace Groupy.Interop;

/// <summary>查询拖动成组修饰键的全局按下状态（同时识别左右键）。</summary>
public static class ModifierKeyState
{
    public static bool IsPressed(string? modifier)
    {
        return AppSettings.NormalizeGroupModifier(modifier) switch
        {
            "alt" => IsAnyPressed(NativeMethods.VK_LMENU, NativeMethods.VK_RMENU),
            "shift" => IsAnyPressed(NativeMethods.VK_LSHIFT, NativeMethods.VK_RSHIFT),
            _ => IsAnyPressed(NativeMethods.VK_LCONTROL, NativeMethods.VK_RCONTROL),
        };
    }

    private static bool IsAnyPressed(int leftKey, int rightKey)
        => IsKeyDown(leftKey) || IsKeyDown(rightKey);

    private static bool IsKeyDown(int virtualKey)
        => (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;
}
