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
        var host = new SIPSorceryWebRtcService(localDataOnly: true);
        var guest = new SIPSorceryWebRtcService(localDataOnly: true);
        var fromHost = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fromGuest = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cursor = new TaskCompletionSource<(double,double)>(TaskCreationOptions.RunContinuationsAsynchronously);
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
