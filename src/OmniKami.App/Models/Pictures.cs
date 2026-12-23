using Avalonia.Media.Imaging;
using OmniKami.Windows;
using SkiaSharp;

namespace OmniKami.App.Models;

/// <summary>The pictures of the games, ready to draw. Null for a game that has none.</summary>
public sealed class Pictures(GameHub hub)
{
    // One that did not arrive is asked for again, but not each time the list is seen.
    private readonly Dictionary<int, (Bitmap? Picture, DateTime Asked)> _kept = [];

    public async Task<Bitmap?> Of(KnownGame game)
    {
        if (game.Profile.SteamAppId is not { } id) return null;
        if (_kept.TryGetValue(id, out var kept) && (kept.Picture is not null || DateTime.UtcNow - kept.Asked < TimeSpan.FromMinutes(5))) return kept.Picture;
        var picture = await Task.Run(async () => await hub.Handheld.Picture(id) is { } file ? Decode(file) : null);
        _kept[id] = (picture, DateTime.UtcNow);
        return picture;
    }

    private static Bitmap? Decode(byte[] file)
    {
        try
        {
            // A small file can hold a huge image, so its size is looked at before giving it memory.
            using var codec = SKCodec.Create(new MemoryStream(file));
            return codec is null || (long)codec.Info.Width * codec.Info.Height > 4_000_000 ? null : Bitmap.DecodeToWidth(new MemoryStream(file), 460);
        }
        catch (Exception) { return null; } // damaged: the initial of the game will do
    }
}
