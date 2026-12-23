using System;
using UnityEngine;

// One texel per moving sample. Point sampling retains the exact signed offset
// on WebGL 2 without invalidating Unity's interleaved mesh vertex buffers.
internal sealed class ClothOffsets : IDisposable
{
    const int Width = 64;
    public Texture2D Texture { get; private set; }
    Color[] pixels;

    public void Resize(int count)
    {
        int rows = Mathf.Max(1,(count+Width-1)/Width);
        if (Texture && Texture.height >= rows)
        {
            Array.Clear(pixels,0,pixels.Length);
            return;
        }
        Dispose();
        Texture = new Texture2D(Width,rows,TextureFormat.RGBAFloat,false,true)
        {
            name = "Cloth displacement", filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        pixels = new Color[Width*rows];
    }

    public Vector2 UV(int i) => new Vector2((i%Width+.5f)/Width,(i/Width+.5f)/Texture.height);
    public void Set(int i, Vector3 v, float loss=0) => pixels[i] = new Color(v.x,v.y,v.z,loss);
    public void Clear() => Array.Clear(pixels,0,pixels.Length);

    public void Upload()
    {
        Texture.SetPixelData(pixels,0);
        Texture.Apply(false,false);
    }

    public void Dispose()
    {
        if (Texture) UnityEngine.Object.Destroy(Texture);
        Texture = null;
    }
}
