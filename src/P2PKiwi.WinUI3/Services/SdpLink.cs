using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace TokiCast.WinUI3.Services;

public static class SdpLink
{
    private static readonly Regex Room = new("^[0-9a-f]{8}$", RegexOptions.CultureInvariant);
    private static readonly Regex Payload = new("^[a-zA-Z0-9_-]+$", RegexOptions.CultureInvariant);
    private const int MaxLink = 48_000;
    private const int MaxSdp = 128_000;

    public static string BuildOfferLink(string roomId, string sdp) => Build(roomId, "o", sdp);
    public static string BuildAnswerLink(string roomId, string sdp) => Build(roomId, "a", sdp);
    private static string Build(string roomId, string kind, string sdp)
    {
        if (!Room.IsMatch(roomId)) throw new FormatException("房间号不正确。");
        var bytes = Encoding.UTF8.GetBytes(sdp);
        if (bytes.Length > MaxSdp) throw new FormatException("连接信息太长。");
        using var data = new MemoryStream();
        using (var encoder = new DeflateStream(data, CompressionLevel.Optimal, true))
            encoder.Write(bytes);
        var token = Convert.ToBase64String(data.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var link = $"tokicast://session/{roomId}#{kind}={token}";
        if (link.Length > MaxLink) throw new FormatException("连接凭据太长。");
        return link;
    }

    public static (string RoomId, string Kind, string Sdp) Parse(string link)
    {
        try
        {
            var text = link.Trim();
            const string prefix = "tokicast://session/";
            if (text.Length > MaxLink || !text.StartsWith(prefix, StringComparison.Ordinal))
                throw new FormatException();
            var parts = text[prefix.Length..].Split('#', 2);
            if (parts.Length != 2 || !Room.IsMatch(parts[0]) || parts[1].Length <= 2 ||
                parts[1][1] != '=' || parts[1][0] is not ('o' or 'a')) throw new FormatException();
            var token = parts[1][2..];
            if (!Payload.IsMatch(token)) throw new FormatException();
            var b64 = token.Replace('-', '+').Replace('_', '/').PadRight((token.Length + 3) / 4 * 4, '=');
            using var input = new MemoryStream(Convert.FromBase64String(b64));
            using var decoder = new DeflateStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[4096];
            int count;
            while ((count = decoder.Read(buffer)) > 0)
            {
                if (output.Length + count > MaxSdp) throw new FormatException();
                output.Write(buffer, 0, count);
            }
            var sdp = new UTF8Encoding(false, true).GetString(output.ToArray());
            if (!sdp.StartsWith("v=0", StringComparison.Ordinal)) throw new FormatException();
            return (parts[0], parts[1][..1], sdp);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or DecoderFallbackException)
        {
            throw new FormatException("请粘贴新版本 TokiCast 生成的完整连接凭据。", e);
        }
    }
}
