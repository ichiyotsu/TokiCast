# TokiCast

Windows 原生一对一投屏与会话。打开应用后可以发起分享或加入，对方也需要运行同一版本的 TokiCast。

1. 发起方在 Windows 系统选择器选择窗口或屏幕，复制 TokiCast 邀请凭据。
2. 加入方把整条凭据粘贴到 TokiCast，复制生成的加入回执。
3. 发起方粘贴同一会话的回执并确认连接。无需打开第三方网站；短房间号不是连接凭据。

现有媒体栈使用 Windows Graphics Capture、SIPSorcery 与 FFmpeg。旧版凭据不兼容。当前仅一对一；浏览器直接观看、系统声音共享、远程控制、额外 MLS/SFrame 均不是本预览提供的能力。录制输出和设备驱动行为需要真机复测。STUN/TURN 由网络设置选择，不承担应用信令。

界面走 [WinUI 3](https://github.com/microsoft/microsoft-ui-xaml) 和 [Windows App SDK](https://github.com/microsoft/WindowsAppSDK) 原生控件；参考 [WinUI Gallery](https://github.com/microsoft/WinUI-Gallery)。[Windows Community Toolkit](https://github.com/CommunityToolkit/Windows) 留作未来确有缺口时选用，不添加重复依赖。

## 开发与来源

Visual Studio 2022 + Windows 应用开发工作负载；遗留解决方案/项目路径及安装包身份仍保留，避免与既有发布配置冲突。
界面及协议参考归属、图标和发行历史见 [历史参考与许可](docs/legacy-reference.md)，既有版权与归属不变。
