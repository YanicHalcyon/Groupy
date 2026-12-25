# Groupy（M2）

受 Stardock Groupy 启发的 Windows 桌面窗口标签分组工具，使用 **C# / .NET 10 + WPF + P/Invoke** 实现。
当前为 M2 交互完善版：一个独立的置顶标签条，可以把任意**普通权限**的可见顶层窗口加入当前组，支持把窗口标题栏拖到另一窗口自动成组、拖动标签排序与拖出拆分，点击标签在窗口之间切换。不向第三方进程注入代码，不嵌入/不接管目标窗口。

> 声明：本项目为独立实现，与 Stardock 及其产品 Groupy 无关联，也未获其认可或支持。

## 功能（M1 + M2）

- 独立悬浮标签条，可拖动移动位置，位置随配置保存
- 添加窗口到当前组：
  - 全局热键 `Ctrl+Alt+G`：添加当前前台窗口
  - 标签条 `+` 按钮 / 托盘“从列表添加窗口...”：打开窗口选择器，可按标题或进程名过滤
- 点击标签：恢复（若最小化）并激活对应窗口到前台
- 激活态跟随当前前台窗口；前台窗口不在组内时无高亮
- 标签实时显示窗口标题，标题变化自动刷新
- 拖动一个普通窗口的标题栏时按住成组按键（默认 `Ctrl`，可设为 `Alt` / `Shift`），且松手时仍按住该键，才会把两者加入当前组；目标已在组内则只加入被拖窗口，两者均不在组内则按“目标窗口、被拖窗口”顺序一起加入；未按或中途松开按键、缩放、取消拖动和最大化窗口还原都不会触发
- 标签拖拽排序：在标签条内按住标签拖动，显示蓝色插入位置线，松手后按新顺序保存
- 标签拖出拆分：把标签拖出标签条区域后松手，该窗口移出当前组（窗口保持打开）；拖动中按 `Esc` 取消
- 从组移除：标签上的 `✕` 或右键菜单“移出组（不关闭窗口）”；目标窗口被销毁时标签自动清理，并在前台切换和添加窗口前兜底清理已失效句柄
- 关闭标签条只隐藏到托盘，不关闭组内任何窗口；托盘菜单可重新显示或退出
- 托盘右键“设置...”打开设置页，可调整：
  - 标签条宽度（360–1920 DIP）
  - 标签条不透明度（50%–100%）
  - 标签最大宽度（80–320 DIP）
  - 标签条始终置顶
  - 启动时显示标签条
  - 拖动成组按键：`Ctrl` / `Alt` / `Shift`（默认 `Ctrl`）
  - 重置标签条位置到主屏幕顶部居中
- 全部配置保存到 `Groupy.exe` 同目录的 `config.toml`，下次启动自动匹配并恢复仍存活的窗口
- 首次启动且 `config.toml` 不存在时，会只读导入旧的 `%APPDATA%\Groupy\config.json` 并写入 `config.toml`；旧文件保留不删，之后不再写入用户目录

## 环境要求

- Windows 10 / 11 x64
- .NET SDK 10（开发时使用 10.0.403 x64）。本机 `PATH` 上的 `dotnet` 可能是 x86 运行时（没有 SDK），构建时请改用 `C:\Program Files\dotnet\dotnet.exe`

## 构建、运行、测试

```powershell
# 构建（首次需要能访问 NuGet 还原 Tomlyn 2.11.6；还原后可离线构建）
& 'C:\Program Files\dotnet\dotnet.exe' build .\Groupy.sln -c Release

# 运行
.\src\Groupy\bin\x64\Release\net10.0-windows\Groupy.exe

# 运行测试（零依赖的轻量控制台测试运行器，先完成上面的 Release 构建）
.\tests\Groupy.Tests\bin\x64\Release\net10.0-windows\Groupy.Tests.exe
```

## 使用说明

1. 启动 `Groupy.exe` 后，屏幕上方会出现标签条，托盘出现托盘图标。
2. 切到想分组的窗口，按 `Ctrl+Alt+G`；或点击标签条上的 `+` 从列表选择窗口。
3. 按住成组按键（默认 `Ctrl`）拖动窗口标题栏到另一个普通权限、有标题的可见窗口上，保持按键直到松手，即自动成组；未按按键或松手前已松开按键不会成组。
4. 点击标签切换到对应窗口；按住标签拖动可调整顺序；将标签拖出标签条后松手可移出组（不会关闭窗口）；按 `Esc` 取消拖动；点击 `✕` 或右键菜单也可移出组。
5. 调整外观和行为：右键托盘图标 → “设置...”，修改后点击“保存”立即生效。
6. 退出：右键托盘图标 → “退出 Groupy”。

## 配置文件

所有持久化数据保存在 `Groupy.exe` 同目录的 `config.toml`，包括窗口分组、标签条位置、外观和启动设置，例如：

```toml
version = 1
active_group_id = "g1"
bar_left = 600.0
bar_top = 8.0
bar_width = 720.0
topmost = true
opacity = 1.0
tab_max_width = 180.0
show_bar_on_startup = true
group_modifier = "ctrl"

[[groups]]
id = "g1"
name = "默认组"

[[groups.windows]]
process_name = "notepad"
executable_path = "C:\\Windows\\System32\\notepad.exe"
title = "无标题 - 记事本"
class_name = "Notepad"
```

如果 exe 所在目录没有写权限（例如放在 `Program Files` 下），保存时会提示错误；建议把程序放在用户可写目录。旧版本的 `%APPDATA%\Groupy\config.json` 只会被读取一次用于迁移，不会删除也不会继续写入。

## 已知限制（M2 范围）

- 仅支持与 Groupy 同权限级别（普通权限）的窗口；以管理员身份运行的窗口会被排除，需要时请以管理员身份运行 Groupy
- 标签条是独立置顶浮条，不是融合进目标窗口标题栏的原生标签
- 只维护一个活动组，不支持多组；“拖出拆分”是移出当前组，不是新建第二个标签组
- 被拖窗口以普通权限运行且不能是最大化窗口；只在标题栏移动结束时判定，缩放到目标窗口不会触发生成组
- 重启恢复只匹配仍在运行的窗口，不会自动启动缺失的程序
- 没有窗口缩略图预览、自动归组规则、开机自启和安装包（属于 M3）

## 目录结构

```
Groupy.sln
src/Groupy/
  App.xaml(.cs)              应用入口、托盘、热键、事件路由、配置保存
  Models/                    WindowEntry / TabGroup / AppConfig / AppSettings
  Services/
    GroupManager.cs          活动组的纯逻辑：增删、标题、活动态、快照
    WindowMatcher.cs         重启恢复时的窗口匹配算法（纯逻辑）
    ConfigStore.cs           config.toml 原子读写与旧 JSON 一次性迁移
  Interop/
    NativeMethods.cs         Win32 P/Invoke
    WindowEnumerator.cs      可见顶层窗口枚举与过滤
    WindowActivator.cs       恢复并激活目标窗口
    WindowEventWatcher.cs    SetWinEventHook 进程外事件监听
    WindowDropResolver.cs    标题栏拖放时查找光标下的可成组窗口与几何判断
    ModifierKeyState.cs      查询拖动成组按键的全局按下状态
  UI/
    TabBarWindow.xaml(.cs)   标签条窗口
    WindowPickerWindow.xaml(.cs) 窗口选择对话框
    SettingsWindow.xaml(.cs) 设置页面
    TabItemViewModel.cs      标签项视图模型
tests/Groupy.Tests/          控制台测试运行器（设置/TOML 配置、组逻辑、恢复匹配）
```

## 后续路线

- M2 已完成：拖动标题栏到另一窗口自动成组、标签拖拽排序/拖出拆分、窗口销毁自动清理标签
- 后续 M2 补充：`Ctrl+Tab` 组内切换、最小化同步
- M3：自动归组/排除规则、多显示器与 DPI 细节打磨、开机自启、安装包

## License

本项目采用 [MIT License](LICENSE) 授权。

Copyright (c) 2026 Yanic Halcyon
