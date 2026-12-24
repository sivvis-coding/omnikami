using Avalonia.Media.Imaging;
using SoraKami.Windows;
using SkiaSharp;

namespace SoraKami.App.Models;

/// <summary>The pictures of the games, ready to draw. Null for a game that has none.</summary>
public sealed class Pictures(GameHub hub)
{
    // One that did not arrive is asked for again, but not each time the list is seen.
    private readonly Dictionary<int, (Task<Bitmap?> Picture, DateTime Asked)> _kept = [];

    public Task<Bitmap?> Of(KnownGame game)
    {
        if (game.Profile.SteamAppId is not { } id) return Task.FromResult<Bitmap?>(null);
        if (_kept.TryGetValue(id, out var kept) && (kept.Picture is { IsCompleted: false } or { IsCompletedSuccessfully: true, Result: not null }
            || DateTime.UtcNow - kept.Asked < TimeSpan.FromMinutes(5))) return kept.Picture;
        var picture = Task.Run(async () => await hub.Handheld.Picture(id) is { } file ? Decode(file) : null);
        _kept[id] = (picture, DateTime.UtcNow);
        return picture;
    }

    /// <param name="tall">It may be higher than it is wide.</param>
    internal static Bitmap? Decode(byte[] file, bool tall = false)
    {
        try
        {
            // A small file can hold a huge image, or a tall one that becomes huge at this width. They are all wide.
            var size = SKBitmap.DecodeBounds(file);
            return size.IsEmpty || size.Height > (tall ? 4 : 1) * size.Width || (long)size.Width * size.Height > 4_000_000 ? null : Bitmap.DecodeToWidth(new MemoryStream(file), 460);
        }
        catch (Exception) { return null; } // damaged: the initial of the game will do
    }
}
