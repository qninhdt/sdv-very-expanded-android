using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework.Reflection;
using xTile;

namespace StardewModdingAPI.Framework.Content;

/// <summary>Encapsulates access and changes to content being read from a data file.</summary>
internal class AssetDataForObject : AssetData<object>, IAssetData
{
    /*********
    ** Fields
    *********/
    /// <summary>Simplifies access to private code.</summary>
    private readonly Reflector Reflection;

    /// <summary>Optional CPU batching context active during <c>ApplyEditors</c> for <see cref="Texture2D"/> assets.</summary>
    private ImageEditBatchContext? ImageBatchContext;


    /*********
    ** Public methods
    *********/
    /// <summary>Attach or detach a CPU batching context for consecutive image edits.</summary>
    internal void SetImageBatchContext(ImageEditBatchContext? batchContext)
    {
        this.ImageBatchContext = batchContext;
    }

    /// <summary>Get the underlying asset object without triggering a pending image batch flush.</summary>
    internal object RawData => base.Data;

    /// <summary>Construct an instance.</summary>
    /// <param name="locale">The content's locale code, if the content is localized.</param>
    /// <param name="assetName">The asset name being read.</param>
    /// <param name="data">The content data being read.</param>
    /// <param name="getNormalizedPath">Normalizes an asset key to match the cache key.</param>
    /// <param name="reflection">Simplifies access to private code.</param>
    /// <param name="onDataReplaced">A callback to invoke when the data is replaced (if any).</param>
    public AssetDataForObject(string? locale, IAssetName assetName, object data, Func<string, string> getNormalizedPath, Reflector reflection, Action<object>? onDataReplaced = null)
        : base(locale, assetName, data, getNormalizedPath, onDataReplaced)
    {
        this.Reflection = reflection;
    }

    /// <summary>Construct an instance.</summary>
    /// <param name="info">The asset metadata.</param>
    /// <param name="data">The content data being read.</param>
    /// <param name="getNormalizedPath">Normalizes an asset key to match the cache key.</param>
    /// <param name="reflection">Simplifies access to private code.</param>
    /// <param name="onDataReplaced">A callback to invoke when the data is replaced (if any).</param>
    public AssetDataForObject(IAssetInfo info, object data, Func<string, string> getNormalizedPath, Reflector reflection, Action<object>? onDataReplaced = null)
        : this(info.Locale, info.Name, data, getNormalizedPath, reflection, onDataReplaced) { }

    /// <inheritdoc />
    public IAssetDataForDictionary<TKey, TValue> AsDictionary<TKey, TValue>()
    {
        return new AssetDataForDictionary<TKey, TValue>(this.Locale, this.Name, this.GetData<IDictionary<TKey, TValue>>(), this.GetNormalizedPath, this.ReplaceWith);
    }

    /// <inheritdoc />
    public override object Data
    {
        get
        {
            this.ImageBatchContext?.Flush();
            return base.Data;
        }
        protected set => base.Data = value;
    }

    /// <inheritdoc />
    public IAssetDataForImage AsImage()
    {
        if (base.Data is not Texture2D texture)
            throw new InvalidCastException($"The content data of type {base.Data.GetType().FullName} can't be converted to the requested {typeof(Texture2D).FullName}.");
        return new AssetDataForImage(this.Locale, this.Name, texture, this.GetNormalizedPath, value =>
        {
            this.ImageBatchContext?.Invalidate();
            this.ReplaceWith(value);
        }, this.ImageBatchContext);
    }

    /// <inheritdoc />
    public IAssetDataForMap AsMap()
    {
        return new AssetDataForMap(this.Locale, this.Name, this.GetData<Map>(), this.GetNormalizedPath, this.ReplaceWith, this.Reflection);
    }

    /// <inheritdoc />
    public TData GetData<TData>()
    {
        this.ImageBatchContext?.Flush();
        if (base.Data is not TData data)
            throw new InvalidCastException($"The content data of type {base.Data.GetType().FullName} can't be converted to the requested {typeof(TData).FullName}.");
        return data;
    }
}
