using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace AsciiWallpaper.Core.Engine;

/// <summary>
/// Pre-rendered ASCII frames and per-frame timing delays extracted from an animated GIF.
/// </summary>
public sealed record GifAsciiData(
    [property: JsonPropertyName("frames")] string[] Frames,
    [property: JsonPropertyName("delaysMs")] int[] DelaysMs,
    [property: JsonPropertyName("cols")] int Columns,
    [property: JsonPropertyName("rows")] int Rows);

/// <summary>
/// Converts animated or static GIF files into monospace ASCII frames using GDI+
/// (<see cref="FrameDimension.Time"/>) without holding an open file lock.
/// </summary>
public static class GifAsciiConverter
{
    private const int PropertyTagFrameDelay = 0x5100;
    private const string DensityRamp = " .:-=+*#%@";
    private const int DefaultColumns = 120;
    private const int MinColumns = 40;
    private const int MaxColumns = 140;
    private const int MaxRows = 90;
    private const int MaxFrames = 600;
    private const double MonospaceAspectCorrection = 0.52;
    private const int DefaultDelayMs = 100;
    private const int MinDelayMs = 20;
    private const int MaxDelayMs = 10000;

    /// <summary>
    /// Reads all frames and delays from <paramref name="gifPath"/> and converts each frame
    /// into a newline-delimited ASCII art string using the density ramp <c> .:-=+*#%@</c>.
    /// </summary>
    public static GifAsciiData ConvertFromFile(string gifPath, int targetColumns = DefaultColumns)
    {
        if (string.IsNullOrWhiteSpace(gifPath))
        {
            throw new ArgumentException("GIF dosya yolu boş olamaz.", nameof(gifPath));
        }

        if (!File.Exists(gifPath))
        {
            throw new FileNotFoundException("Seçilen GIF dosyası bulunamadı.", gifPath);
        }

        byte[] fileBytes = File.ReadAllBytes(gifPath);
        using MemoryStream memoryStream = new(fileBytes, writable: false);
        using Image image = Image.FromStream(memoryStream, useEmbeddedColorManagement: false, validateImageData: true);

        if (image.Width <= 0 || image.Height <= 0)
        {
            throw new InvalidDataException("Geçersiz GIF boyutları.");
        }

        (int cols, int rows) = ComputeGridDimensions(image.Width, image.Height, targetColumns);
        (FrameDimension? timeDimension, int frameCount) = ResolveFrameDimension(image);
        frameCount = Math.Clamp(frameCount, 1, MaxFrames);

        int[] delaysMs = ReadFrameDelays(image, frameCount);
        string[] frames = new string[frameCount];

        using Bitmap scaledBitmap = new(cols, rows, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(scaledBitmap);
        graphics.CompositingMode = CompositingMode.SourceOver;
        graphics.CompositingQuality = CompositingQuality.HighSpeed;
        graphics.InterpolationMode = InterpolationMode.Bilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;

        Rectangle destRect = new(0, 0, cols, rows);
        Rectangle lockRect = new(0, 0, cols, rows);
        int rowStrideBytes = cols * 4;
        byte[] pixelBuffer = new byte[rowStrideBytes * rows];
        char[] frameChars = new char[(cols + 1) * rows - 1];

        int rampMax = DensityRamp.Length - 1;
        double rampScale = rampMax / 255.0;

        for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            if (timeDimension is not null)
            {
                image.SelectActiveFrame(timeDimension, frameIndex);
            }

            graphics.Clear(Color.Black);
            graphics.DrawImage(image, destRect, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);

            BitmapData bitmapData = scaledBitmap.LockBits(lockRect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bitmapData.Stride;
                if (stride == rowStrideBytes)
                {
                    Marshal.Copy(bitmapData.Scan0, pixelBuffer, 0, pixelBuffer.Length);
                }
                else
                {
                    for (int y = 0; y < rows; y++)
                    {
                        IntPtr srcRow = IntPtr.Add(bitmapData.Scan0, y * stride);
                        Marshal.Copy(srcRow, pixelBuffer, y * rowStrideBytes, rowStrideBytes);
                    }
                }
            }
            finally
            {
                scaledBitmap.UnlockBits(bitmapData);
            }

            int outIdx = 0;
            for (int y = 0; y < rows; y++)
            {
                int rowOffset = y * rowStrideBytes;
                for (int x = 0; x < cols; x++)
                {
                    int pxOffset = rowOffset + (x * 4);
                    byte b = pixelBuffer[pxOffset];
                    byte g = pixelBuffer[pxOffset + 1];
                    byte r = pixelBuffer[pxOffset + 2];
                    byte a = pixelBuffer[pxOffset + 3];

                    double alpha = a / 255.0;
                    double luminance = (0.299 * r + 0.587 * g + 0.114 * b) * alpha;
                    int rampIdx = (int)Math.Round(luminance * rampScale);
                    if (rampIdx < 0)
                    {
                        rampIdx = 0;
                    }
                    else if (rampIdx > rampMax)
                    {
                        rampIdx = rampMax;
                    }

                    frameChars[outIdx++] = DensityRamp[rampIdx];
                }

                if (y < rows - 1)
                {
                    frameChars[outIdx++] = '\n';
                }
            }

            frames[frameIndex] = new string(frameChars);
        }

        return new GifAsciiData(frames, delaysMs, cols, rows);
    }

    /// <summary>
    /// Converts a GIF file asynchronously on a background thread pool thread.
    /// </summary>
    public static Task<GifAsciiData> ConvertFromFileAsync(
        string gifPath,
        int targetColumns = DefaultColumns,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ConvertFromFile(gifPath, targetColumns);
        }, cancellationToken);
    }

    private static (int Columns, int Rows) ComputeGridDimensions(int imageWidth, int imageHeight, int targetColumns)
    {
        int cols = Math.Clamp(targetColumns, MinColumns, MaxColumns);
        double aspectRatio = (double)imageHeight / imageWidth;
        int rows = Math.Max(1, (int)Math.Round(cols * aspectRatio * MonospaceAspectCorrection));

        if (rows > MaxRows)
        {
            double scale = (double)MaxRows / rows;
            rows = MaxRows;
            cols = Math.Clamp((int)Math.Round(cols * scale), MinColumns, MaxColumns);
        }

        return (cols, rows);
    }

    private static (FrameDimension? Dimension, int FrameCount) ResolveFrameDimension(Image image)
    {
        Guid[] dimensions = image.FrameDimensionsList;
        for (int i = 0; i < dimensions.Length; i++)
        {
            if (dimensions[i] == FrameDimension.Time.Guid)
            {
                FrameDimension dimension = new(dimensions[i]);
                int count = Math.Max(1, image.GetFrameCount(dimension));
                return (dimension, count);
            }
        }

        return (null, 1);
    }

    private static int[] ReadFrameDelays(Image image, int frameCount)
    {
        int[] delays = new int[frameCount];
        Array.Fill(delays, DefaultDelayMs);

        try
        {
            if (!Array.Exists(image.PropertyIdList, id => id == PropertyTagFrameDelay))
            {
                return delays;
            }

            PropertyItem? delayProperty = image.GetPropertyItem(PropertyTagFrameDelay);
            byte[]? rawBytes = delayProperty?.Value;
            if (rawBytes is null || rawBytes.Length < 4)
            {
                return delays;
            }

            int availableEntries = rawBytes.Length / 4;
            for (int i = 0; i < frameCount; i++)
            {
                int entryIndex = i < availableEntries ? i : availableEntries - 1;
                int centiseconds = BitConverter.ToInt32(rawBytes, entryIndex * 4);
                int ms = centiseconds * 10;
                delays[i] = ms < MinDelayMs
                    ? DefaultDelayMs
                    : Math.Min(ms, MaxDelayMs);
            }
        }
        catch
        {
            // Fall back to DefaultDelayMs if GIF metadata is malformed.
        }

        return delays;
    }
}
