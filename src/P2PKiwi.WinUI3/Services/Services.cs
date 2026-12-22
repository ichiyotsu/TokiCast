using TokiCast.WinUI3.Models;

namespace TokiCast.WinUI3.Services;

/// <summary>房间管理：创建 / 加入 / 允许加入 / 离开。房间只在内存里，关闭即销毁，不存账号。</summary>
public interface ISessionManager
{
    SessionInfo? Current { get; }
    IWebRtcService? Rtc { get; }
    Task<SessionInfo> CreateSessionAsync(SessionOptions options);
    Task<SessionInfo> JoinSessionAsync(string inviteLinkOrCode);
    Task CompleteSessionAsync(string answerLink);
    Task LeaveCurrentAsync();
}

public sealed class SessionManager : ISessionManager
{
    /// <summary>全应用共用一个房间管理：主页创建的房间，会话页看到的是同一个，否则成员表与聊天各自为空。</summary>
    public static SessionManager Shared { get; } = new();

    private SessionInfo? _current;
    public SessionInfo? Current => _current;
    public IWebRtcService? Rtc { get; private set; }
    // 传输代次：Create/Join/Leave 各算一次；建 offer 要等 ICE（1~5 秒），
    // 期间若有更新的调用，先完成的那个必须关掉自己的 RTC 再退出，不能覆盖 Rtc。
    private int _transportGeneration;

    public async Task<SessionInfo> CreateSessionAsync(SessionOptions options)
    {
        var generation = ++_transportGeneration;
        await CloseCurrentTransportAsync();
        // 房间 ID：短码即可；真正握手靠 SDP，不靠 roomId。
        var roomId = Convert.ToHexString(Guid.NewGuid().ToByteArray())[..8].ToLowerInvariant();
        var name = AppSettings.Current.UserName;
        // 建 offer（等 ICE 收集完成，约 1~5 秒）再生成邀请链接；失败直接抛错，不造假会话。
        var rtc = new SIPSorceryWebRtcService();
        string link;
        try { link = await rtc.CreateOfferAsync(roomId, options.CaptureItem); }
        catch { try { await rtc.CloseAsync(); } catch { } throw; }
        if (generation != _transportGeneration)
        {
            // 已被更新的调用取代：关掉这个 RTC 再退出，避免泄漏。
            try { await rtc.CloseAsync(); } catch { }
            throw new OperationCanceledException("已被新的会话取代。");
        }
        Rtc = rtc;
        _current = new SessionInfo(roomId, link,
            new[] { new Participant("me", $"{name}（主持人）", IsHost: true) }, IsHost: true);
        return _current;
    }

    public async Task<SessionInfo> JoinSessionAsync(string inviteLinkOrCode)
    {
        if (SdpLink.Parse(inviteLinkOrCode).Kind != "o") throw new FormatException("加入需要对方的邀请凭据，不是回执。");
        var generation = ++_transportGeneration;
        await CloseCurrentTransportAsync();
        var name = AppSettings.Current.UserName;
        // 用邀请链接里的 offer 建 answer；只有 8 位码时 SdpLink.Parse 会抛错（需要完整链接）。
        var rtc = new SIPSorceryWebRtcService();
        (string roomId, string answerLink) result;
        try { result = await rtc.CreateAnswerAsync(inviteLinkOrCode.Trim()); }
        catch { try { await rtc.CloseAsync(); } catch { } throw; }
        var (roomId, answerLink) = result;
        if (generation != _transportGeneration)
        {
            try { await rtc.CloseAsync(); } catch { }
            throw new OperationCanceledException("已被新的会话取代。");
        }
        Rtc = rtc;
        _current = new SessionInfo(roomId, inviteLinkOrCode,
            new[]
            {
                new Participant("host", "主持人", IsHost: true),
                new Participant("me", name, IsHost: false),
            }, IsHost: false, AnswerLink: answerLink);
        return _current;
    }

    /// <summary>主持方：粘贴加入方发回的 answer 链接，完成连接。</summary>
    public async Task CompleteSessionAsync(string answerLink)
    {
        if (Rtc == null || _current == null || !_current.IsHost)
            throw new InvalidOperationException("没有正在等待的分享，先点「开始分享」。");
        var answer = SdpLink.Parse(answerLink);
        if (answer.Kind != "a" || answer.RoomId != _current.RoomId)
            throw new FormatException("这条加入回执不属于当前会话。");
        await Rtc.SetRemoteAnswerAsync(answerLink);
    }

    public async Task LeaveCurrentAsync()
    {
        // 离开也算一次代次：进行中的 Create/Join 完成时会被判定为已取代，不再复活会话。
        _transportGeneration++;
        await CloseCurrentTransportAsync();
    }

    private async Task CloseCurrentTransportAsync()
    {
        var previous = Rtc;
        Rtc = null;
        _current = null;
        if (previous != null)
        {
            try { await previous.CloseAsync(); } catch { }
        }
    }
}

/// <summary>
/// WebRTC 传输：SIPSorcery 实现（见 WebRtcService.cs）。1 对 1；offer/answer 走邀请链接交换，无中心信令。
/// 媒体只有 DTLS-SRTP 传输加密——SIPSorcery 没有 MLS/SFrame，E2EE 开关只存值、不接线、不亮徽标。
/// </summary>
public interface IWebRtcService
{
    bool IsConnected { get; }
    bool IsMicMuted { get; }
    bool IsRecording { get; }
    /// <summary>主持方：建 offer，返回含 offer 的邀请链接。</summary>
    Task<string> CreateOfferAsync(string roomId, Windows.Graphics.Capture.GraphicsCaptureItem? captureItem);
    /// <summary>加入方：用邀请链接建 answer，返回（房间码，发回主持人的 answer 链接）。</summary>
    Task<(string RoomId, string AnswerLink)> CreateAnswerAsync(string offerLink);
    /// <summary>主持方：粘贴 answer 链接，完成连接。</summary>
    Task SetRemoteAnswerAsync(string answerLink);
    Task SendChatAsync(string text);            // 可靠 DataChannel
    Task SendCursorAsync(double x, double y);   // 不可靠 DataChannel，相对坐标 0..1
    Task SendControlAsync(byte[] frame);        // 远程控制帧，需对方授权后才发（Phase 1 未接线）
    Task SetMicMutedAsync(bool muted);
    Task StartRecordingAsync(string filePath);
    Task StopRecordingAsync();
    Task CloseAsync();
    event Action<ChatMessage>? ChatMessageReceived;
    event Action<string, string, double, double>? RemoteCursorReceived;
    /// <summary>远端视频解码帧：BGRA8 字节 + 宽 + 高（供 WriteableBitmap 显示）。</summary>
    event Action<byte[], int, int>? RemoteVideoFrameReceived;
    /// <summary>说话电平 RMS 0..1（本机：解码后的编码帧；远端：收到的编码帧）。</summary>
    event Action<double>? LocalSpeakingLevelChanged;
    event Action<double>? RemoteSpeakingLevelChanged;
    event Action<PeerConnectionState>? ConnectionStateChanged;
    event Action<string>? ErrorOccurred;
}
