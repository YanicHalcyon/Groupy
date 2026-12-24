# Groupy（初版 / M1）

受 Stardock Groupy 启发的 Windows 桌面窗口标签分组工具，使用 **C# / .NET 10 + WPF + P/Invoke** 实现。
本仓库是 M1 首个可用版：一个独立的置顶标签条，可以把任意**普通权限**的可见顶层窗口加入当前组，点击标签在窗口之间切换。不向第三方进程注入代码，不嵌入/不接管目标窗口。

> 声明：本项目为独立实现，与 Stardock 及其产品 Groupy 无关联，也未获其认可或支持。

## 功能（M1）

- 独立悬浮标签条，可拖动移动位置，位置随配置保存
- 添加窗口到当前组：
  - 全局热键 `Ctrl+Alt+G`：添加当前前台窗口
  - 标签条 `+` 按钮 / 托盘“从列表添加窗口...”：打开窗口选择器，可按标题或进程名过滤
- 点击标签：恢复（若最小化）并激活对应窗口到前台
- 激活态跟随当前前台窗口；前台窗口不在组内时无高亮
- 标签实时显示窗口标题，标题变化自动刷新
- 从组移除：标签上的 `✕` 或右键菜单“移出组（不关闭窗口）”；目标窗口被销毁时标签自动清理
- 关闭标签条只隐藏到托盘，不关闭组内任何窗口；托盘菜单可重新显示或退出
- 组配置保存到 `%APPDATA%\Groupy\config.json`，下次启动自动匹配并恢复仍存活的窗口

## 环境要求

- Windows 10 / 11 x64
- .NET SDK 10（开发时使用 10.0.403 x64）。本机 `PATH` 上的 `dotnet` 可能是 x86 运行时（没有 SDK），构建时请改用 `C:\Program Files\dotnet\dotnet.exe`

## 构建、运行、测试

```powershell
# 构建（无任何 NuGet 依赖，可离线构建）
& 'C:\Program Files\dotnet\dotnet.exe' build .\Groupy.sln -c Release

# 运行
.\src\Groupy\bin\x64\Release\net10.0-windows\Groupy.exe

# 运行测试（零依赖的轻量控制台测试运行器，先完成上面的 Release 构建）
.\tests\Groupy.Tests\bin\x64\Release\net10.0-windows\Groupy.Tests.exe
```

## 使用说明

1. 启动 `Groupy.exe` 后，屏幕上方会出现标签条，托盘出现托盘图标。
2. 切到想分组的窗口，按 `Ctrl+Alt+G`；或点击标签条上的 `+` 从列表选择窗口。
3. 点击标签切换到对应窗口；点击 `✕` 把窗口移出组（不会关闭窗口）。
4. 退出：右键托盘图标 → “退出 Groupy”。

## 已知限制（M1 范围）

- 仅支持与 Groupy 同权限级别（普通权限）的窗口；以管理员身份运行的窗口会被排除，需要时请以管理员身份运行 Groupy
- 标签条是独立置顶浮条，不是融合进目标窗口标题栏的原生标签
- 初版只维护一个活动组，不支持多组
- 重启恢复只匹配仍在运行的窗口，不会自动启动缺失的程序
- 没有窗口缩略图预览、自动归组规则、标签拖拽排序/拖出拆分、设置界面、开机自启和安装包（属于 M2/M3）

## 目录结构

```
Groupy.sln
src/Groupy/
  App.xaml(.cs)              应用入口、托盘、热键、事件路由、配置保存
  Models/                    WindowEntry / TabGroup / AppConfig
  Services/
    GroupManager.cs          活动组的纯逻辑：增删、标题、活动态、快照
    WindowMatcher.cs         重启恢复时的窗口匹配算法（纯逻辑）
    ConfigStore.cs           JSON 配置原子读写
  Interop/
    NativeMethods.cs         Win32 P/Invoke
    WindowEnumerator.cs      可见顶层窗口枚举与过滤
    WindowActivator.cs       恢复并激活目标窗口
    WindowEventWatcher.cs    SetWinEventHook 进程外事件监听
  UI/
    TabBarWindow.xaml(.cs)   标签条窗口
    WindowPickerWindow.xaml(.cs) 窗口选择对话框
    TabItemViewModel.cs      标签项视图模型
tests/Groupy.Tests/          控制台测试运行器（配置读写、组逻辑、恢复匹配）
```

## 后续路线

- M2：拖动标题栏到另一窗口自动成组、标签拖拽排序/拖出拆分、`Ctrl+Tab` 组内切换、最小化同步
- M3：设置界面、自动归组/排除规则、多显示器与 DPI 细节打磨、开机自启、安装包

## License

本项目采用 [MIT License](LICENSE) 授权。

Copyright (c) 2026 Yanic Halcyon
