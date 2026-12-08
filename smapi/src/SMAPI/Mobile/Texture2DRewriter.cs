using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Android.Hardware.Lights;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mono.Cecil;
using Mono.Cecil.Cil;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Framework.ModLoading.Rewriters;

namespace StardewModdingAPI.Mobile.Facade;
[HarmonyPatch]
public static class Texture2DRewriter
{
    static void CropPixels(
        Color[] srcPixels, Color[] dstPixels,
        int srcWidth, int srcHeight,
        int dstWidth, int dstHeight)
    {
        //Console.WriteLine($"Crop Pixel: src size: {srcWidth} x {srcHeight}");
        //Console.WriteLine($"Crop Pixel: dst size: {dstWidth} x {dstHeight}");

        //use simple loop
        if (dstWidth <= 32 && dstHeight <= 32)
        {
            for (int y = 0; y < dstHeight; y++)
            {
                for (int x = 0; x < dstWidth; x++)
                {
                    int sourceIndex = y * srcWidth + x;
                    int targetIndex = y * dstWidth + x;
                    dstPixels[targetIndex] = srcPixels[sourceIndex];
                }
            }

            return;
        }

        //check if size height more than width
        //we should ForEach in y
        //!! if it's same size we don't crop,
        //we just clone it

        if (dstHeight > dstWidth)
        {
            Parallel.For(0, dstHeight, y =>
            {
                int sourceIndex = y * srcWidth;
                int targetIndex = y * dstWidth;
                Array.Copy(srcPixels, sourceIndex, dstPixels, targetIndex, dstWidth);
            });
        }
        else if (dstHeight < dstWidth)
        {
            Parallel.For(0, dstWidth, x =>
            {
                int sourceIndex = x * srcHeight;
                int targetIndex = x * dstHeight;
                Array.Copy(srcPixels, sourceIndex, dstPixels, targetIndex, dstHeight);
            });
        }
        else //it same size
        {
            Array.Copy(srcPixels, dstPixels, dstPixels.Length);
        }
    }
    public static void Fix_GetDataForPC(this Texture2D texture, Color[] data)
    {
        try
        {
            if (texture.ActualWidth == texture.Width
                && texture.ActualHeight == texture.Height)
            {
                //correct size
                texture.GetData(data);
                return;
            }

            var monitor = SCore.Instance.SMAPIMonitor;
            //monitor.Log($"try fix GetDataForPC(); texture: {texture.Name}, crop resize to: {texture.Width}x{texture.Height}");

            //correct to data pixels
            Color[] srcPixels = new Color[texture.ActualWidth * texture.ActualHeight];
            texture.GetData(srcPixels);

            //crop image
            CropPixels(srcPixels, data,
                texture.ActualWidth, texture.ActualHeight,
                texture.Width, texture.Height);
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
        }
    }

    public static MethodInfo Fix_GetData_MethodInfo = AccessTools.Method(typeof(Texture2DRewriter), nameof(Fix_GetDataForPC));
    public static bool RewriterCallback(
        MapMethodWithCallback mapMethod,
        MethodReference method,
        ModuleDefinition module, ILProcessor cil, Instruction instruction)
    {

        switch (method.FullName)
        {
            case "System.Void Microsoft.Xna.Framework.Graphics.Texture2D::GetData<Microsoft.Xna.Framework.Color>(!!0[])":
                if (instruction.OpCode == OpCodes.Callvirt)
                    instruction.OpCode = OpCodes.Call;
                instruction.Operand = module.ImportReference(Fix_GetData_MethodInfo);
                return true;//mark rewrite
            default:
                return false;//no rewrite
        }
    }

    static readonly FieldInfo GlTexture_Field = AccessTools.Field(typeof(Texture), "glTexture");
    static readonly FieldInfo GlTarget_Field = AccessTools.Field(typeof(Texture), "glTarget");
    static readonly FieldInfo GlInternalFormat_Field = AccessTools.Field(typeof(Texture), "glInternalFormat");
    static readonly FieldInfo GlFormat_Field = AccessTools.Field(typeof(Texture), "glFormat");
    static readonly FieldInfo GlType_Field = AccessTools.Field(typeof(Texture), "glType");
    static readonly FieldInfo GlLastSamplerState_Field = AccessTools.Field(typeof(Texture), "glLastSamplerState");
    static readonly FieldInfo Format_Field = AccessTools.Field(typeof(Texture), "_format");
    static readonly FieldInfo LevelCount_Field = AccessTools.Field(typeof(Texture), "_levelCount");
    static readonly FieldInfo ArraySize_Field = AccessTools.Field(typeof(Texture2D), "ArraySize");

    /// <summary>
    /// Transfers the GPU texture handle and dimensions from a temporary <paramref name="src"/> texture into
    /// <paramref name="dst"/> in O(1) with ZERO <c>glReadPixels</c> GPU pipeline stalls and ZERO pixel buffer copies.
    /// Swaps <c>dst.glTexture</c> into <paramref name="src"/> so disposing <paramref name="src"/> cleanly frees the old GL texture.
    /// </summary>
    internal static bool TrySwapTextureHandle(Texture2D dst, Texture2D src)
    {
        if (dst == null || src == null || dst.IsDisposed || src.IsDisposed)
            return false;
        if (ReferenceEquals(dst, src) || dst is RenderTarget2D || src is RenderTarget2D)
            return false;
        if (!ReferenceEquals(dst.GraphicsDevice, src.GraphicsDevice) || GlTexture_Field == null)
            return false;

        int srcGlTex = (int)GlTexture_Field.GetValue(src)!;
        if (srcGlTex < 0)
            return false;

        // Swap GL texture handles so src.Dispose() frees dst's previous GPU texture
        int oldGlTex = (int)GlTexture_Field.GetValue(dst)!;
        GlTexture_Field.SetValue(dst, srcGlTex);
        GlTexture_Field.SetValue(src, oldGlTex);

        // Copy dimensions & format metadata
        width_Field.SetValue(dst, src.Width);
        height_Field.SetValue(dst, src.Height);
        ActualWidth_Prop.SetValue(dst, src.ActualWidth);
        ActualHeight_Prop.SetValue(dst, src.ActualHeight);
        TexelWidth_Prop.SetValue(dst, TexelWidth_Prop.GetValue(src));
        TexelHeight_Prop.SetValue(dst, TexelHeight_Prop.GetValue(src));

        if (ArraySize_Field != null)
            ArraySize_Field.SetValue(dst, ArraySize_Field.GetValue(src));
        if (Format_Field != null)
            Format_Field.SetValue(dst, Format_Field.GetValue(src));
        if (LevelCount_Field != null)
            LevelCount_Field.SetValue(dst, LevelCount_Field.GetValue(src));
        if (GlTarget_Field != null)
            GlTarget_Field.SetValue(dst, GlTarget_Field.GetValue(src));
        if (GlInternalFormat_Field != null)
            GlInternalFormat_Field.SetValue(dst, GlInternalFormat_Field.GetValue(src));
        if (GlFormat_Field != null)
            GlFormat_Field.SetValue(dst, GlFormat_Field.GetValue(src));
        if (GlType_Field != null)
            GlType_Field.SetValue(dst, GlType_Field.GetValue(src));
        if (GlLastSamplerState_Field != null)
            GlLastSamplerState_Field.SetValue(dst, null);

        // Invalidate any bound texture slot holding dst so MonoGame rebinds the new GL handle
        var gd = dst.GraphicsDevice;
        if (gd != null)
        {
            var textures = gd.Textures;
            for (int i = 0; i < 4; i++)
            {
                if (ReferenceEquals(textures[i], dst))
                    textures[i] = null;
            }
        }

        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Texture2D), nameof(Texture2D.CopyFromTexture))]
    static bool FixCopyFromTexture(Texture2D __instance, Texture2D other)
    {
        var srcTexture = other;
        var dstTexture = __instance;

        // get data (pooled buffer to avoid LOH churn on large sheets)
        int pixelCount = other.ActualWidth * other.ActualHeight;
        Color[] dataInActualSize = ArrayPool<Color>.Shared.Rent(pixelCount);
        try
        {
            other.GetData(0, null, dataInActualSize, 0, pixelCount);

            width_Field.SetValue(dstTexture, srcTexture.Width);
            height_Field.SetValue(dstTexture, srcTexture.Height);
            ActualWidth_Prop.SetValue(dstTexture, srcTexture.ActualWidth);
            ActualHeight_Prop.SetValue(dstTexture, srcTexture.ActualHeight);
            TexelWidth_Prop.SetValue(dstTexture, TexelWidth_Prop.GetValue(other));
            TexelHeight_Prop.SetValue(dstTexture, TexelHeight_Prop.GetValue(other));

            dstTexture.SetData(0, null, dataInActualSize, 0, pixelCount);
        }
        finally
        {
            ArrayPool<Color>.Shared.Return(dataInActualSize);
        }

        return false;
    }
    static PropertyInfo TexelWidth_Prop = AccessTools.Property(typeof(Texture2D), "TexelWidth");
    static PropertyInfo TexelHeight_Prop = AccessTools.Property(typeof(Texture2D), "TexelHeight");
    static PropertyInfo ActualWidth_Prop = AccessTools.Property(typeof(Texture2D), "ActualWidth");
    static PropertyInfo ActualHeight_Prop = AccessTools.Property(typeof(Texture2D), "ActualHeight");
    static FieldInfo width_Field = AccessTools.Field(typeof(Texture2D), "width");
    static FieldInfo height_Field = AccessTools.Field(typeof(Texture2D), "height");
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Texture2D), "GetColorData")]
    static bool Fix_GetColorData(ref Color[] __result, Texture2D __instance)
    {
        var texture = __instance;
        switch (texture.Format)
        {
            case SurfaceFormat.Color:
                Color[] pixels = new Color[texture.ActualWidth * texture.ActualHeight];
                texture.GetData(pixels);
                //return value
                __result = pixels;
                //skip original method
                return false;
        }

        return true;
    }



}
