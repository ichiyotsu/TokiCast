#if DEBUG
using System.Net;
using System.Net.NetworkInformation;

namespace TokiCast.WinUI3.Services;

internal static class LocalTransportSmoke
{
    private static void AssertLocalCandidates(string token)
    {
        var interfaces = NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(x => x.GetIPProperties().UnicastAddresses)
            .Select(x => x.Address.ToString()).ToHashSet();
        var candidates = SdpLink.Parse(token).Sdp.Split('\n')
            .Where(x => x.Trim().StartsWith("a=candidate:", StringComparison.Ordinal)).ToArray();
        if (candidates.Length == 0) throw new InvalidOperationException("No host candidates.");
        foreach (var candidate in candidates)
        {
            var parts = candidate.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 8 || parts[7] != "host" || !IPAddress.TryParse(parts[4], out var address) ||
                (!IPAddress.IsLoopback(address) && !interfaces.Contains(address.ToString())))
                throw new InvalidOperationException("A non-local candidate was advertised.");
        }
    }

    internal static async Task RunAsync()
    {
        const string room = "a1b2c3d4";
        var video = Environment.GetEnvironmentVariable("TOKICAST_CI_SYNTHETIC_VIDEO") == "1";
        var host = new SIPSorceryWebRtcService(localDataOnly: true, syntheticVideo: video);
        var guest = new SIPSorceryWebRtcService(localDataOnly: true, syntheticVideo: video);
        var frame = new TaskCompletionSource<(int, int, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.RemoteVideoFrameReceived += (pixels,w,h) => frame.TrySetResult((w,h,pixels.Length));
        var fromHost = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fromGuest = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cursor = new TaskCompletionSource<(double,double)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var mediaErrors = new System.Collections.Concurrent.ConcurrentQueue<string>();
        host.ErrorOccurred += error => mediaErrors.Enqueue(error);
        guest.ErrorOccurred += error => mediaErrors.Enqueue(error);
        guest.ChatMessageReceived += message => fromHost.TrySetResult(message.Text);
        host.ChatMessageReceived += message => fromGuest.TrySetResult(message.Text);
        guest.RemoteCursorReceived += (_, _, x, y) => cursor.TrySetResult((x, y));
        try
        {
            var offer = await host.CreateOfferAsync(room, null);
            AssertLocalCandidates(offer);
            var (_, answer) = await guest.CreateAnswerAsync(offer);
            AssertLocalCandidates(answer);
            var differentRoom = SdpLink.BuildAnswerLink("01234567", SdpLink.Parse(answer).Sdp);
            try { await host.SetRemoteAnswerAsync(differentRoom); throw new InvalidOperationException("Accepted foreign answer."); }
            catch (FormatException) { }
            await host.SetRemoteAnswerAsync(answer);
            for (var attempt = 0; attempt < 60; attempt++)
            {
                if (!fromHost.Task.IsCompleted) await host.SendChatAsync("host-fixture");
                if (!fromGuest.Task.IsCompleted) await guest.SendChatAsync("guest-样本");
                if (!cursor.Task.IsCompleted) await host.SendCursorAsync(0.25, 0.75);
                if (fromHost.Task.IsCompleted && fromGuest.Task.IsCompleted && cursor.Task.IsCompleted) break;
                await Task.Delay(300);
            }
            if (!fromHost.Task.IsCompletedSuccessfully || fromHost.Task.Result != "host-fixture" ||
                !fromGuest.Task.IsCompletedSuccessfully || fromGuest.Task.Result != "guest-样本" ||
                !cursor.Task.IsCompletedSuccessfully || cursor.Task.Result != (0.25, 0.75))
                throw new InvalidOperationException("Synthetic messages or cursor data were not exchanged correctly.");
            if (video)
            {
                var submitted = await host.SendSyntheticFrameAsync();
                if (submitted == 0) throw new InvalidOperationException("The synthetic H.264 encoder yielded no frame.");
                if (await Task.WhenAny(frame.Task, Task.Delay(10000)) != frame.Task)
                    throw new InvalidOperationException($"H.264 frame absent after {submitted} sent and {guest.ReceivedVideoPackets} RTP frames received. {string.Join("; ", mediaErrors)}");
                if (await frame.Task != (96,64,96*64*4))
                    throw new InvalidOperationException("Synthetic H.264 frame had invalid dimensions.");
            }
        }
        finally
        {
            await host.CloseAsync();
            await guest.CloseAsync();
        }
        if (host.IsConnected || guest.IsConnected) throw new InvalidOperationException("Closing left a peer connected.");
    }
}
#endif
