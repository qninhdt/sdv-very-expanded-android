using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Mobile;
using StardewValley;

namespace StardewModdingAPI.Framework.Content;

/// <summary>Encapsulates access and changes to image content being read from a data file.</summary>
internal class AssetDataForImage : AssetData<Texture2D>, IAssetDataForImage
{
    /*********
    ** Fields
    *********/
    /// <summary>The minimum value to consider non-transparent.</summary>
    /// <remarks>On Linux/macOS, fully transparent pixels may have an alpha up to 4 for some reason.</remarks>
    private const byte MinOpacity = 5;

    /// <summary>Optional CPU batching context shared across consecutive image edits.</summary>
    private readonly ImageEditBatchContext? BatchContext;


    /*********
    ** Accessors
    *********/
    /// <inheritdoc />
    public override Texture2D Data
    {
        get
        {
            this.BatchContext?.Flush();
            return base.Data;
        }
        protected set => base.Data = value;
    }


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="locale">The content's locale code, if the content is localized.</param>
    /// <param name="assetName">The asset name being read.</param>
    /// <param name="data">The content data being read.</param>
    /// <param name="getNormalizedPath">Normalizes an asset key to match the cache key.</param>
    /// <param name="onDataReplaced">A callback to invoke when the data is replaced (if any).</param>
    /// <param name="batchContext">Optional CPU batching context shared across consecutive image edits.</param>
    public AssetDataForImage(string? locale, IAssetName assetName, Texture2D data, Func<string, string> getNormalizedPath, Action<Texture2D> onDataReplaced, ImageEditBatchContext? batchContext = null)
        : base(locale, assetName, data, getNormalizedPath, onDataReplaced)
    {
        this.BatchContext = batchContext;
    }

    /// <inheritdoc />
    public void PatchImage(IRawTextureData source, Rectangle? sourceArea = null, Rectangle? targetArea = null, PatchMode patchMode = PatchMode.Replace)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source), "Can't patch from null source data.");

        // get normalized bounds (uses base.Data dimensions without triggering a GPU flush)
        Texture2D targetTex = base.Data;
        this.GetPatchBounds(ref sourceArea, ref targetArea, source.Width, source.Height, targetTex);
        if (source.Data.Length < (sourceArea.Value.Bottom - 1) * source.Width + sourceArea.Value.Right)
            throw new ArgumentException("Can't apply image patch because the source image is smaller than the source area.", nameof(source));
        int areaX = sourceArea.Value.X;
        int areaY = sourceArea.Value.Y;
        int areaWidth = sourceArea.Value.Width;
        int areaHeight = sourceArea.Value.Height;

        // Fast CPU-batched path: runs entirely in CPU RAM across consecutive edits (zero per-patch GPU/MainThread hops)
        if (this.BatchContext != null && this.BatchContext.TryPatchRaw(targetTex, source.Data, source.Width, source.Height, sourceArea.Value, targetArea.Value, patchMode))
            return;

#if SMAPI_FOR_ANDROID
        if (AndroidMainThread.IsOnBackgroundThread)
        {
            AndroidMainThread.InvokeOnMainThread(() =>
            {
                this.PatchImage(source, sourceArea, targetArea, patchMode);
            }, null);//don't log 

            return;
        }
#endif

        // shortcut: if the area width matches the source image, we can apply the image as-is without needing
        // to copy the pixels into a smaller subset. It's fine if the source is taller than the area, since we'll
        // just ignore the extra data at the end of the pixel array.
        if (areaWidth == source.Width)
        {
            this.PatchImageImpl(source.Data, source.Width, source.Height, sourceArea.Value, targetArea.Value, patchMode, areaY);
            return;
        }

        // else copy the pixels within the smaller area & apply that
        int pixelCount = areaWidth * areaHeight;
        Color[] sourceData = ArrayPool<Color>.Shared.Rent(pixelCount);
        try
        {
            for (int y = areaY, maxY = areaY + areaHeight; y < maxY; y++)
            {
                int sourceIndex = (y * source.Width) + areaX;
                int targetIndex = (y - areaY) * areaWidth;
                Array.Copy(source.Data, sourceIndex, sourceData, targetIndex, areaWidth);
            }

            this.PatchImageImpl(sourceData, source.Width, source.Height, sourceArea.Value, targetArea.Value, patchMode);
        }
        finally
        {
            ArrayPool<Color>.Shared.Return(sourceData);
        }
    }

    /// <inheritdoc />
    public void PatchImage(Texture2D source, Rectangle? sourceArea = null, Rectangle? targetArea = null, PatchMode patchMode = PatchMode.Replace)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source), "Can't patch from a null source texture.");

        Texture2D targetTex = base.Data;
        if (ReferenceEquals(source, targetTex))
            this.BatchContext?.Flush();

#if SMAPI_FOR_ANDROID
        if (AndroidMainThread.IsOnBackgroundThread)
        {
            AndroidMainThread.InvokeOnMainThread(() =>
            {
                this.PatchImage(source, sourceArea, targetArea, patchMode);
            });
            return;
        }
#endif
        // get normalized bounds
        this.GetPatchBounds(ref sourceArea, ref targetArea, source.Width, source.Height, targetTex);
        if (!source.Bounds.Contains(sourceArea.Value))
            throw new ArgumentOutOfRangeException(nameof(sourceArea), "The source area is outside the bounds of the source texture.");

        // get source data & apply
        int pixelCount = sourceArea.Value.Width * sourceArea.Value.Height;
        Color[] sourceData = ArrayPool<Color>.Shared.Rent(pixelCount);
        try
        {
            source.GetData(0, sourceArea, sourceData, 0, pixelCount);
            if (this.BatchContext != null && this.BatchContext.TryPatchPacked(targetTex, sourceData, sourceArea.Value, targetArea.Value, patchMode))
                return;
            this.PatchImageImpl(sourceData, source.Width, source.Height, sourceArea.Value, targetArea.Value, patchMode);
        }
        finally
        {
            ArrayPool<Color>.Shared.Return(sourceData);
        }
    }

    /// <inheritdoc />
    public bool ExtendImage(int minWidth, int minHeight)
    {
        Texture2D original = base.Data;
        if (original.Width >= minWidth && original.Height >= minHeight)
            return false;

        this.BatchContext?.Flush();
        Texture2D texture = new Texture2D(Game1.graphics.GraphicsDevice, Math.Max(original.Width, minWidth), Math.Max(original.Height, minHeight)).SetName(original.Name);
        this.BatchContext?.Invalidate();
        this.ReplaceWith(texture);
        this.PatchImage(original);
        return true;
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Get the bounds for an image patch.</summary>
    /// <param name="sourceArea">The source area to set if needed.</param>
    /// <param name="targetArea">The target area to set if needed.</param>
    /// <param name="sourceWidth">The width of the full source image.</param>
    /// <param name="sourceHeight">The height of the full source image.</param>
    /// <param name="target">The target texture.</param>
    private void GetPatchBounds([NotNull] ref Rectangle? sourceArea, [NotNull] ref Rectangle? targetArea, int sourceWidth, int sourceHeight, Texture2D target)
    {
        sourceArea ??= new Rectangle(0, 0, sourceWidth, sourceHeight);
        targetArea ??= new Rectangle(0, 0, Math.Min(sourceArea.Value.Width, target.Width), Math.Min(sourceArea.Value.Height, target.Height));
    }

    /// <summary>Overwrite part of the image.</summary>
    /// <param name="sourceData">The image data to patch into the content.</param>
    /// <param name="sourceWidth">The pixel width of the original source image.</param>
    /// <param name="sourceHeight">The pixel height of the original source image.</param>
    /// <param name="sourceArea">The part of the <paramref name="sourceData"/> to copy (or <c>null</c> to take the whole texture). This must be within the bounds of the <paramref name="sourceData"/> texture.</param>
    /// <param name="targetArea">The part of the content to patch (or <c>null</c> to patch the whole texture). The original content within this area will be erased. This must be within the bounds of the existing spritesheet.</param>
    /// <param name="patchMode">Indicates how an image should be patched.</param>
    /// <param name="startRow">The row to start on, for the sourceData.</param>
    /// <exception cref="ArgumentNullException">One of the arguments is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The <paramref name="targetArea"/> is outside the bounds of the spritesheet.</exception>
    /// <exception cref="InvalidOperationException">The content being read isn't an image.</exception>
    private void PatchImageImpl(Color[] sourceData, int sourceWidth, int sourceHeight, Rectangle sourceArea, Rectangle targetArea, PatchMode patchMode, int startRow = 0)
    {
#if SMAPI_FOR_ANDROID
        if (AndroidMainThread.IsOnMainThread is false)
        {
            Console.WriteLine("Warning!! you are try to patchImage with thread ID: " + Thread.CurrentThread.ManagedThreadId);
            Console.WriteLine("but your main thread id: " + AndroidMainThread.MainThread.ManagedThreadId);
            //try invoke on main thread
            AndroidMainThread.InvokeOnMainThread(() =>
            {
                this.PatchImageImpl(sourceData, sourceWidth, sourceHeight, sourceArea, targetArea, patchMode, startRow);
            }, null);

            return;
        }
#endif

        // get texture info
        Texture2D target = base.Data;
        int pixelCount = sourceArea.Width * sourceArea.Height;
        int firstPixel = startRow * sourceArea.Width;
        int lastPixel = firstPixel + pixelCount - 1;

        // validate
        if (sourceArea.X < 0 || sourceArea.Y < 0 || sourceArea.Right > sourceWidth || sourceArea.Bottom > sourceHeight)
            throw new ArgumentOutOfRangeException(nameof(sourceArea), "The source area is outside the bounds of the source texture.");
        if (!target.Bounds.Contains(targetArea))
            throw new ArgumentOutOfRangeException(nameof(targetArea), "The target area is outside the bounds of the target texture.");
        if (sourceArea.Size != targetArea.Size)
            throw new InvalidOperationException("The source and target areas must be the same size.");

        // shortcut: replace the entire area
        if (patchMode == PatchMode.Replace)
        {
            target.SetData(0, targetArea, sourceData, firstPixel, pixelCount);
            return;
        }

        // skip transparent pixels at the start & end (e.g. large spritesheet with a few sprites replaced)
        int startIndex = -1;
        int endIndex = -1;
        for (int i = firstPixel; i <= lastPixel; i++)
        {
            if (sourceData[i].A >= AssetDataForImage.MinOpacity)
            {
                startIndex = i;
                break;
            }
        }
        if (startIndex == -1)
            return; // blank texture

        for (int i = lastPixel; i >= startIndex; i--)
        {
            if (sourceData[i].A >= AssetDataForImage.MinOpacity)
            {
                endIndex = i;
                break;
            }
        }
        if (endIndex == -1)
            return; // ???

        // update target rectangle
        int sourceOffset;
        {
            int topOffset = startIndex / sourceArea.Width;
            int bottomOffset = endIndex / sourceArea.Width;

            targetArea = new(targetArea.X, targetArea.Y + topOffset - startRow, targetArea.Width, bottomOffset - topOffset + 1);
            pixelCount = targetArea.Width * targetArea.Height;
            sourceOffset = topOffset * sourceArea.Width;
        }

        // apply
        Color[] mergedData = ArrayPool<Color>.Shared.Rent(pixelCount);
        try
        {
            target.GetData(0, targetArea, mergedData, 0, pixelCount);

            for (int i = startIndex; i <= endIndex; i++)
            {
                // get source pixel
                Color above = sourceData[i];
                if (above.A < AssetDataForImage.MinOpacity)
                    continue;

                // get target pixel
                int targetIndex = i - sourceOffset;
                Color below = mergedData[targetIndex];

                // apply
                if (patchMode == PatchMode.Overlay)
                {
                    // merge pixels
                    if (below.A < AssetDataForImage.MinOpacity || above.A == byte.MaxValue)
                        mergedData[targetIndex] = above;
                    else
                    {
                        // This performs a conventional alpha blend for the pixels, which are already
                        // premultiplied by the content pipeline. The formula is derived from
                        // https://blogs.msdn.microsoft.com/shawnhar/2009/11/06/premultiplied-alpha/.
                        float alphaBelow = 1 - (above.A / 255f);
                        mergedData[targetIndex] = new Color(
                            r: (int)(above.R + (below.R * alphaBelow)),
                            g: (int)(above.G + (below.G * alphaBelow)),
                            b: (int)(above.B + (below.B * alphaBelow)),
                            alpha: Math.Max(above.A, below.A)
                        );
                    }
                }
                else
                {
                    // subtract mask alpha
                    int newAlpha = below.A - above.A;
                    if (newAlpha <= 0)
                        mergedData[targetIndex] = Color.Transparent;
                    else
                    {
                        // Since the pixels are already premultiplied by the pipeline based on the
                        // alpha, rescale the RGB channels too to match the new alpha.
                        float scale = (float)newAlpha / below.A;
                        mergedData[targetIndex] = new Color(
                            r: (int)Math.Clamp(Math.Round(below.R * scale), 0, 255),
                            g: (int)Math.Clamp(Math.Round(below.G * scale), 0, 255),
                            b: (int)Math.Clamp(Math.Round(below.B * scale), 0, 255),
                            alpha: newAlpha
                        );
                    }
                }
            }

            target.SetData(0, targetArea, mergedData, 0, pixelCount);
        }
        finally
        {
            ArrayPool<Color>.Shared.Return(mergedData);
        }
    }
}

/// <summary>
/// Batches consecutive <see cref="IAssetDataForImage.PatchImage"/> operations against the same
/// <see cref="Texture2D"/> in a pooled CPU pixel buffer and uploads the dirty rows to the GPU once,
/// eliminating dozens of per-patch <c>GetData</c>/<c>SetData</c> and main-thread round-trips.
/// </summary>
internal sealed class ImageEditBatchContext : IDisposable
{
    private const byte MinOpacity = 5;

    private readonly bool EagerActivate;
    private Texture2D? Target;
    private Color[]? Pixels;
    private int Width;
    private int Height;
    private int PatchCalls;
    private bool Dirty;
    private int DirtyMinY;
    private int DirtyMaxY;

    public ImageEditBatchContext(bool eagerActivate)
    {
        this.EagerActivate = eagerActivate;
    }

    public bool TryPatchRaw(Texture2D target, Color[] sourceData, int sourceWidth, int sourceHeight, Rectangle sourceArea, Rectangle targetArea, PatchMode patchMode)
    {
        if (sourceArea.X < 0 || sourceArea.Y < 0 || sourceArea.Right > sourceWidth || sourceArea.Bottom > sourceHeight)
            throw new ArgumentOutOfRangeException(nameof(sourceArea), "The source area is outside the bounds of the source texture.");
        if (!target.Bounds.Contains(targetArea))
            throw new ArgumentOutOfRangeException(nameof(targetArea), "The target area is outside the bounds of the target texture.");
        if (sourceArea.Size != targetArea.Size)
            throw new InvalidOperationException("The source and target areas must be the same size.");

        if (!this.ShouldUseCpuBuffer(target))
            return false;

        this.EnsureLoaded(target, skipInitialGetData: patchMode == PatchMode.Replace && targetArea.X == 0 && targetArea.Y == 0 && targetArea.Width == target.Width && targetArea.Height == target.Height);
        this.BlendIntoBuffer(sourceData, sourceWidth, sourceArea.X, sourceArea.Y, targetArea, patchMode);
        return true;
    }

    public bool TryPatchPacked(Texture2D target, Color[] packedSourceData, Rectangle sourceArea, Rectangle targetArea, PatchMode patchMode)
    {
        if (!target.Bounds.Contains(targetArea))
            throw new ArgumentOutOfRangeException(nameof(targetArea), "The target area is outside the bounds of the target texture.");
        if (sourceArea.Size != targetArea.Size)
            throw new InvalidOperationException("The source and target areas must be the same size.");

        if (!this.ShouldUseCpuBuffer(target))
            return false;

        this.EnsureLoaded(target, skipInitialGetData: patchMode == PatchMode.Replace && targetArea.X == 0 && targetArea.Y == 0 && targetArea.Width == target.Width && targetArea.Height == target.Height);
        this.BlendIntoBuffer(packedSourceData, sourceArea.Width, 0, 0, targetArea, patchMode);
        return true;
    }

    private bool ShouldUseCpuBuffer(Texture2D target)
    {
        if (this.Target != null && !ReferenceEquals(this.Target, target))
        {
            this.Flush();
            this.Invalidate();
        }

        // Guard against absurdly huge textures (> 4096x4096 = 64 MB)
        if ((long)target.Width * target.Height > 4096L * 4096L)
            return false;

        this.PatchCalls++;
        if (this.Pixels != null)
            return true;

        // Activate immediately when multiple editors target this texture, or on the 2nd patch in a single editor
        return this.EagerActivate || this.PatchCalls >= 2;
    }

    private void EnsureLoaded(Texture2D target, bool skipInitialGetData)
    {
        if (this.Pixels != null && ReferenceEquals(this.Target, target))
            return;

        this.Invalidate();
        this.Target = target;
        this.Width = target.Width;
        this.Height = target.Height;
        int totalPixels = this.Width * this.Height;
        this.Pixels = ArrayPool<Color>.Shared.Rent(totalPixels);
        this.Dirty = false;
        this.DirtyMinY = this.Height;
        this.DirtyMaxY = -1;

        if (!skipInitialGetData)
        {
            Color[] buf = this.Pixels;
            int count = totalPixels;
            Rectangle fullRect = new(0, 0, this.Width, this.Height);
#if SMAPI_FOR_ANDROID
            if (AndroidMainThread.IsOnBackgroundThread)
            {
                AndroidMainThread.InvokeOnMainThread(() => target.GetData(0, fullRect, buf, 0, count), null);
            }
            else
            {
                target.GetData(0, fullRect, buf, 0, count);
            }
#else
            target.GetData(0, fullRect, buf, 0, count);
#endif
        }
    }

    private void BlendIntoBuffer(Color[] sourceData, int sourceStride, int srcX, int srcY, Rectangle targetArea, PatchMode patchMode)
    {
        Color[] dst = this.Pixels!;
        int dstWidth = this.Width;
        int rectW = targetArea.Width;
        int rectH = targetArea.Height;
        int dstX = targetArea.X;
        int dstY = targetArea.Y;

        if (patchMode == PatchMode.Replace)
        {
            for (int row = 0; row < rectH; row++)
            {
                Array.Copy(
                    sourceData,
                    ((srcY + row) * sourceStride) + srcX,
                    dst,
                    ((dstY + row) * dstWidth) + dstX,
                    rectW
                );
            }
        }
        else if (patchMode == PatchMode.Overlay)
        {
            for (int row = 0; row < rectH; row++)
            {
                int srcRowOff = ((srcY + row) * sourceStride) + srcX;
                int dstRowOff = ((dstY + row) * dstWidth) + dstX;
                for (int col = 0; col < rectW; col++)
                {
                    Color above = sourceData[srcRowOff + col];
                    if (above.A < MinOpacity)
                        continue;

                    int dstIdx = dstRowOff + col;
                    Color below = dst[dstIdx];
                    if (below.A < MinOpacity || above.A == byte.MaxValue)
                        dst[dstIdx] = above;
                    else
                    {
                        float alphaBelow = 1f - (above.A / 255f);
                        dst[dstIdx] = new Color(
                            r: (int)(above.R + (below.R * alphaBelow)),
                            g: (int)(above.G + (below.G * alphaBelow)),
                            b: (int)(above.B + (below.B * alphaBelow)),
                            alpha: Math.Max(above.A, below.A)
                        );
                    }
                }
            }
        }
        else // PatchMode.Mask
        {
            for (int row = 0; row < rectH; row++)
            {
                int srcRowOff = ((srcY + row) * sourceStride) + srcX;
                int dstRowOff = ((dstY + row) * dstWidth) + dstX;
                for (int col = 0; col < rectW; col++)
                {
                    Color above = sourceData[srcRowOff + col];
                    if (above.A < MinOpacity)
                        continue;

                    int dstIdx = dstRowOff + col;
                    Color below = dst[dstIdx];
                    int newAlpha = below.A - above.A;
                    if (newAlpha <= 0)
                        dst[dstIdx] = Color.Transparent;
                    else
                    {
                        float scale = (float)newAlpha / below.A;
                        dst[dstIdx] = new Color(
                            r: (int)Math.Clamp(Math.Round(below.R * scale), 0, 255),
                            g: (int)Math.Clamp(Math.Round(below.G * scale), 0, 255),
                            b: (int)Math.Clamp(Math.Round(below.B * scale), 0, 255),
                            alpha: newAlpha
                        );
                    }
                }
            }
        }

        this.Dirty = true;
        if (dstY < this.DirtyMinY)
            this.DirtyMinY = dstY;
        int maxY = dstY + rectH - 1;
        if (maxY > this.DirtyMaxY)
            this.DirtyMaxY = maxY;
    }

    public void Flush()
    {
        if (!this.Dirty || this.Pixels == null || this.Target == null || this.Target.IsDisposed)
            return;

        Texture2D target = this.Target;
        Color[] buf = this.Pixels;
        int minY = Math.Max(0, this.DirtyMinY);
        int maxY = Math.Min(this.Height - 1, this.DirtyMaxY);
        int rows = maxY - minY + 1;
        if (rows <= 0)
        {
            this.Dirty = false;
            return;
        }

        Rectangle dirtyRect = new(0, minY, this.Width, rows);
        int startIndex = minY * this.Width;
        int count = rows * this.Width;

#if SMAPI_FOR_ANDROID
        if (AndroidMainThread.IsOnBackgroundThread)
        {
            AndroidMainThread.InvokeOnMainThread(() => target.SetData(0, dirtyRect, buf, startIndex, count), null);
        }
        else
        {
            target.SetData(0, dirtyRect, buf, startIndex, count);
        }
#else
        target.SetData(0, dirtyRect, buf, startIndex, count);
#endif

        this.Dirty = false;
        this.DirtyMinY = this.Height;
        this.DirtyMaxY = -1;
    }

    public void Invalidate()
    {
        if (this.Pixels != null)
        {
            ArrayPool<Color>.Shared.Return(this.Pixels);
            this.Pixels = null;
        }
        this.Target = null;
        this.Dirty = false;
        this.PatchCalls = 0;
    }

    public void Dispose()
    {
        try
        {
            this.Flush();
        }
        finally
        {
            this.Invalidate();
        }
    }
}
