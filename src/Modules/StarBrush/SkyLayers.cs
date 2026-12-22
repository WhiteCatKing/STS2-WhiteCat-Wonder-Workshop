using Godot;
namespace OppressiveCombatUI.Modules.StarBrush;

// Split the supplied artwork in memory once, keeping its RGB colour and star rays.
// The chromatic field can drift slowly while the high frequencies blink separately.
internal static class SkyLayers
{
    internal static (ImageTexture, ImageTexture) Separate(Image image)
    {
        // Split the decoded PNG before generating mipmaps or uploading it.
        // D3D12 readback of the mipmapped RGB texture corrupts its upper rows.
        image.Convert(Image.Format.Rgb8);
        int width = image.GetWidth(), height = image.GetHeight();
        var pixels = image.GetData();
        var stars = new byte[pixels.Length];
        using var small = (Image)image.Duplicate();
        small.Resize(width / 8, height / 8, Image.Interpolation.Trilinear);
        int w = small.GetWidth(), h = small.GetHeight();
        var samples = small.GetData();
        var smooth = new byte[samples.Length];
        // A clipped local mean avoids leaving the cores of bright stars on the sky.
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int r = 0, g = 0, b = 0, n = 0;
                for (int j = Math.Max(0, y - 3); j <= Math.Min(h - 1, y + 3); j++)
                    for (int i = Math.Max(0, x - 3); i <= Math.Min(w - 1, x + 3); i++)
                    {
                        int k = 3 * (j * w + i);
                        r += samples[k]; g += samples[k + 1]; b += samples[k + 2]; n++;
                    }
                int t = 3 * (y * w + x);
                smooth[t] = (byte)Math.Min(samples[t], r / n);
                smooth[t + 1] = (byte)Math.Min(samples[t + 1], g / n);
                smooth[t + 2] = (byte)Math.Min(samples[t + 2], b / n);
            }
        using var sky = Image.CreateFromData(w, h, false, Image.Format.Rgb8, smooth);
        // A second low pass suppresses cross-shaped ghosts when stars fade to zero.
        sky.Resize(w / 3, h / 3, Image.Interpolation.Trilinear);
        sky.Resize(width, height, Image.Interpolation.Cubic);
        var low = sky.GetData();
        for (int i = 0; i < pixels.Length; i++)
        {
            int peak = Math.Max(0, pixels[i] - low[i]);
            stars[i] = (byte)peak;
            pixels[i] = low[i];
        }
        ImageTexture Texture(byte[] data)
        {
            using var plane = Image.CreateFromData(width, height, false, Image.Format.Rgb8, data);
            plane.GenerateMipmaps();
            return ImageTexture.CreateFromImage(plane);
        }
        return (Texture(pixels), Texture(stars));
    }
}