using TokiCast.WinUI3.Services;
const string Room = "aabbccdd";
const string Sdp = "v=0\r\ns=TokiCast\r\n";
if (SdpLink.Parse(SdpLink.BuildOfferLink(Room, Sdp)) != (Room, "o", Sdp)) throw new Exception("offer");
if (SdpLink.Parse(SdpLink.BuildAnswerLink(Room, Sdp)) != (Room, "a", Sdp)) throw new Exception("answer");
foreach (var text in new[] { Room, "https://p2p.kiwi/session/aabbccdd#o=AAAA", "tokicast://session/invalid#o=AAAA", "tokicast://session/aabbccdd#x=AAAA", "tokicast://session/aabbccdd#o=AAAA", "tokicast://session/aabbccdd#o=" + new string('A', 48000) })
{
    try { SdpLink.Parse(text); throw new Exception("accepted invalid input"); }
    catch (FormatException) { }
}
Console.WriteLine("Signaling smoke passed");
