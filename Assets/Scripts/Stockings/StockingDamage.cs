using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Two periodic leg charts, stacked vertically. Red is missing yarn, green is
// the compressed rim, blue marks surviving threads, alpha stores skin relief. Coordinates match Stocking.hlsl.
public sealed class StockingDamage : IDisposable
{
    const int Size = 1024;
    const float Tau = Mathf.PI * 2;
    readonly Color32[] pixels = new Color32[Size * Size * 2];
    readonly List<TearProfile> history = new List<TearProfile>();
    // Shape randomness belongs to new tears; replay/undo keep the stored seed.
    // This sequence deliberately survives Repair and Load.
    readonly System.Random shapeRandom = new System.Random();
    internal IReadOnlyList<TearProfile> Tears => history;
    internal int Revision { get; private set; }

    const int TileSize = 128;
    readonly Color32[] tile = new Color32[TileSize * TileSize];
    readonly Texture2D upload;
    readonly RenderTexture atlas;
    // Only the latest tear needs a snapshot. The largest wrapped rectangle
    // is 1024 x 349 texels; older undo steps replay the original history.
    Color32[] undoPixels;
    RectInt undoRegion;
    RenderTexture previous;
    public Texture Previous => Count > 1 && previous ? (Texture)previous : Texture2D.blackTexture;
    public float FrontHeight => Count == 0 ? 0 : history[Count - 1].height;
    public Texture texture => atlas ? (Texture)atlas : upload;
    public int Count => history.Count;
    public HosieryStyle Style { get; internal set; }
    Vector2 hemOffsets;
    Vector4 hemGrip;

    internal void SetHemPose(Vector2 offsets, Vector4 grip)
    {
        hemOffsets = offsets;
        hemGrip = grip;
    }

    float LocalTop(float side, float u) => Style.HemHeight(side, hemOffsets) + HosieryStyle.GripOffset(side, u, hemGrip);

    static Vector4 AtHeight(Vector4 p, float y)
    {
        // The leg chart's centreline changes with height. Keep U and the
        // circumference at the pinch when recording a tear on the material.
        float dy = y - p.y;
        p.x += Mathf.Sign(p.w) * .047f * dy;
        p.z += .05f * dy;
        p.y = y;
        return p;
    }

    internal void Load(List<TearProfile> saved)
    {
        if (Count == 0 && saved.Count == 0)
            return;
        undoRegion = default;
        Revision++;
        history.Clear();
        history.AddRange(saved);
        Array.Clear(pixels, 0, pixels.Length);
        foreach (var tear in history)
            Draw(tear, false);
        Upload();
    }

    public StockingDamage()
    {
        const CopyTextureSupport required = CopyTextureSupport.Basic | CopyTextureSupport.TextureToRT;
        if ((SystemInfo.copyTextureSupport & required) == required)
        {
            atlas = new RenderTexture(Size, 2 * Size, 0, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm)
            {
                name = "Stocking damage",
                useMipMap = true,
                autoGenerateMips = false
            };
            atlas.Create();
            upload = new Texture2D(TileSize, TileSize, TextureFormat.RGBA32, false, true);
        }
        else
        {
            Debug.Log("Stockings: texture-to-target copy unavailable, uploading the CPU atlas on tears.");
            upload = new Texture2D(Size, 2 * Size, TextureFormat.RGBA32, true, true);
        }

        texture.wrapModeU = TextureWrapMode.Repeat;
        texture.wrapModeV = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Trilinear;
        texture.anisoLevel = 2;
        Upload();
    }

    internal static Vector2 Radial(Vector4 p) => new Vector2(p.x - Mathf.Sign(p.w) * (.031f + .047f * p.y), p.z + .013f - .05f * p.y);
    internal static float U(Vector4 p)
    {
        var r = Radial(p);
        return Mathf.Atan2(r.x, r.y) / Tau + .5f;
    }

    static int Row(Vector4 p) => Mathf.Clamp((int)(p.y * Size), 0, Size - 1) + (p.w > 0 ? Size : 0);
    internal float Relief(Vector4 point, float u)
    {
        if (Count == 0) return 0;
        return PressureHeight(pixels[Row(point) * Size + ((int)(u * Size) & (Size - 1))].a);
    }

    internal float MovingRelief(Vector4 worn, float u, float materialY, float overlap, float age)
    {
        Vector4 point = AtHeight(worn, materialY);
        int row = Row(point), col = (int)(u * Size) & (Size - 1);
        float height = PressureHeight(pixels[row * Size + col].a);
        if (age < .34f && Count > 0)
        {
            float previousHeight = 0;
            if (Count > 1)
            {
                int x = (col - undoRegion.x) & (Size - 1), y = row - undoRegion.y;
                previousHeight = x < undoRegion.width && y >= 0 && y < undoRegion.height ?
                    PressureHeight(undoPixels[y * undoRegion.width + x].a) : height;
            }
            var newest = history[Count - 1];
            float delay = .03f + .13f * Mathf.Clamp01(Mathf.Abs(materialY - newest.point.y) / newest.height);
            height = Mathf.Lerp(previousHeight, height, Mathf.SmoothStep(0, 1, (age - delay) / .17f));
        }
        if (height == 0) return 0;
        float retained = 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(materialY - worn.y) / .012f);
        float loss = retained > 0 && Relief(worn, u) != 0 ? retained * SupportLoss(worn, u) : 0;
        return height * (1 - loss) * (1 - overlap);
    }

    float PressureHeight(byte pressure)
    {
        // Match the signed groove and dome used by the renderer.
        float field = pressure / 255f;
        float groove = Mathf.Clamp01(1 - Mathf.Abs(field - .38f) / .21f);
        groove *= groove * (3 - 2 * groove);
        float dome = Mathf.Clamp01((field - .36f) / .64f);
        return Style.Rise * dome - .00085f * Style.Compression * groove;
    }

    // A single opening is still supported around its perimeter. Where a
    // second opening is close, fewer intact courses can carry that load.
    // Evaluate in the wrapped leg chart, including across the rear UV seam.
    internal float SupportLoss(Vector4 point, float u)
    {
        if (Count < 2)
            return 0;

        float nearest = 0, second = 0;
        foreach (var tear in history)
        {
            float y = point.y - tear.point.y;
            if (point.w * tear.point.w <= 0 || Mathf.Abs(y) >= tear.height * 2.25f)
                continue;
            float x = (Mathf.Repeat(u - U(tear.point) + .5f, 1) - .5f) * tear.circumference;
            x = (x - tear.lean * y) / tear.width;
            y /= tear.height;
            float distance = Mathf.Sqrt(x*x + y*y);
            float influence = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, 2.25f, distance));
            second = Mathf.Max(second, Mathf.Min(nearest, influence));
            nearest = Mathf.Max(nearest, influence);
        }
        return .52f * nearest * second;
    }

    public bool Open(Vector4 point)
    {
        if (Count == 0) return false;
        float u = U(point);
        int col = (int)(u * Size) & (Size - 1);
        if (!Style.HasHem) return pixels[Row(point) * Size + col].r > 175;
        float top = Style.Top, hem = LocalTop(point.w, u), wornY = point.y;
        if (hem < 0 || wornY > hem) return false;
        point.y = HosieryStyle.MaterialHeight(wornY, top, hem);
        int outer = pixels[Row(point) * Size + col].r;
        if (outer <= 175) return false;
        float overlap = HosieryStyle.FoldOverlap(wornY, top, hem);
        if (overlap == 0) return true;
        point.y = HosieryStyle.FoldInnerHeight(point.y, top, hem);
        int inner = pixels[Row(point) * Size + col].r;
        return outer * Mathf.Lerp(1, inner / 255f, overlap) > 175;
    }
    public void Tear(Vector4 point, Vector3 localPull, float strain)
    {
        if (Style.HasHem)
            point = AtHeight(point, HosieryStyle.MaterialHeight(point.y, Style.Top, LocalTop(point.w, U(point))));
        var r = Radial(point).normalized;
        var dir = new Vector2(localPull.x * r.y - localPull.z * r.x, localPull.y);
        var stamp = new TearProfile(point, dir.sqrMagnitude < .00001f ? Vector2.up : dir.normalized, Mathf.Clamp01(strain), history.Count + 1, Style.tearSize, Style.pattern, shapeRandom.Next(1, int.MaxValue));
        Revision++;
        // Keep overlapping holes visible while the newest rupture propagates.
        if (Count > 0)
        {
            if (!previous)
                previous = new RenderTexture(Size, 2 * Size, 0, texture.graphicsFormat)
                {
                    name = "Knit before rupture",
                    wrapMode = TextureWrapMode.Repeat
                };
            if (atlas)
            {
                if (!previous.IsCreated()) previous.Create();
                Graphics.CopyTexture(atlas, 0, 0, previous, 0, 0);
            }
            else
                Graphics.Blit(texture, previous);
        }

        history.Add(stamp);
        Draw(stamp);
        FinishRegionUpload();
    }

    public void Undo()
    {
        if (Count == 0)
            return;
        Revision++;
        history.RemoveAt(Count - 1);
        if (undoRegion.width > 0)
        {
            CopyUndoRegion(undoRegion, true);
            // The rupture shader already requires the exact previous GPU image.
            if (atlas && previous && previous.IsCreated())
                Graphics.CopyTexture(previous, 0, 0, atlas, 0, 0);
            else
                UploadRegion(undoRegion);
            FinishRegionUpload();
            undoRegion = default;
            return;
        }
        Array.Clear(pixels, 0, pixels.Length);
        foreach (var stamp in history)
            Draw(stamp, false);
        Upload();
    }

    public void Repair()
    {
        if (Count == 0)
            return;
        undoRegion = default;
        Revision++;
        history.Clear();
        Array.Clear(pixels, 0, pixels.Length);
        Upload();
    }

    void Upload()
    {
        if (atlas)
        {
            if (Count == 0)
            {
                var previous = RenderTexture.active;
                RenderTexture.active = atlas;
                GL.Clear(false, true, Color.clear);
                RenderTexture.active = previous;
            }
            else
                Region(0, 0, Size, Size * 2);
            atlas.GenerateMips();
        }
        else
        {
            upload.SetPixels32(pixels);
            upload.Apply(true, false);
        }
    }

    // Sample the union of all openings on a local 1 mm grid. Two filtered
    // widths describe the tight contact band and the wider release of pressure.
    // Filtering the union removes internal grooves when two tears merge.
    const int FieldSize = 241;
    const int Middle = FieldSize / 2;
    readonly float[] field = new float[FieldSize * FieldSize];
    readonly float[] broad = new float[FieldSize * FieldSize];
    readonly float[] scratch = new float[FieldSize * FieldSize];

    void Blur(float[] values, int radius, int left, int right, int bottom, int top)
    {
        // Transpose while filtering so both sliding windows read consecutive samples.
        float scale = 1f / (2 * radius + 1);
        for (int pass = 0; pass < 6; pass++)
        {
            float[] src = (pass & 1) == 0 ? values : scratch;
            float[] dst = (pass & 1) == 0 ? scratch : values;
            // The box kernel has finite support. Expand the occupied rectangle
            // by one radius, then transpose its bounds along with the samples.
            Array.Clear(dst, 0, dst.Length);
            int first = Math.Max(0, left - radius), last = Math.Min(FieldSize - 1, right + radius);
            for (int y = bottom; y <= top; y++)
            {
                int row = y * FieldSize;
                float sum = 0;
                for (int x = left; x < first + radius; x++)
                    sum += src[row + x];
                for (int x = first; x <= last; x++)
                {
                    if (x + radius < FieldSize) sum += src[row + x + radius];
                    if (x > radius) sum -= src[row + x - radius - 1];
                    dst[x * FieldSize + y] = sum * scale;
                }
            }
            left = bottom; right = top; bottom = first; top = last;
        }
    }

    static float Sample(float[] map, int i, float x, float y)
    {
        float a = map[i]+(map[i+1]-map[i])*x;
        i+=FieldSize;
        float b = map[i]+(map[i+1]-map[i])*x;
        return a+(b-a)*y;
    }

    readonly int[] columns = new int[FieldSize];
    readonly int[] sampleX = new int[Size];
    readonly float[] fractionX = new float[Size];

    void UpdatePressure(TearProfile tear, int cx, int cy, int start, int span)
    {
        int left = FieldSize, right = -1, bottom = FieldSize, top = -1;
        float columnsPerMm = Size / (1000f * tear.circumference);
        for (int x = 0; x < FieldSize; x++)
            columns[x] = (cx + Mathf.RoundToInt((x-Middle)*columnsPerMm)) & (Size-1);
        for (int y = 0; y < FieldSize; y++)
        {
            int row = Mathf.Clamp(cy + Mathf.RoundToInt((y-Middle)*Size*.001f), start, start+Size-1);
            for (int x = 0; x < FieldSize; x++)
            {
                int col = columns[x];
                // Exclude isolated ladder stitches from the load-bearing opening.
                float missing = Mathf.Clamp01((pixels[row*Size+col].r-122f)/133f);
                field[y*FieldSize+x] = missing;
                if (missing <= 0) continue;
                left = Math.Min(left,x);
                right = Math.Max(right,x);
                bottom = Math.Min(bottom,y);
                top = y;
            }
        }
        if (right < left) return;
        Array.Copy(field, broad, field.Length);
        Blur(field, 3, left, right, bottom, top);
        Blur(broad, 12, left, right, bottom, top);
        for (int dx=-span;dx<span;dx++)
        {
            float x=Middle+dx/columnsPerMm;
            sampleX[dx+span]=(int)x;
            fractionX[dx+span]=x-(int)x;
        }
        // Three radius-12 passes per axis plus one bilinear neighbour.
        int minDx = Math.Max(-span, Mathf.FloorToInt((left - 37 - Middle) * columnsPerMm));
        int maxDx = Math.Min(span, Mathf.CeilToInt((right + 37 - Middle) * columnsPerMm));
        int rows = Mathf.Min(96, Mathf.CeilToInt((tear.height+.039f)*Size));
        for (int row = Mathf.Max(start,cy-rows); row <= Mathf.Min(start+Size-1,cy+rows); row++)
        {
            float y = Middle + (row-cy)*(1000f/Size);
            int iy = (int)y;
            if (iy < bottom - 37 || iy > top + 36) continue;
            for (int dx = minDx; dx < maxDx; dx++)
            {
                int i=iy*FieldSize+sampleX[dx+span];
                float fx=fractionX[dx+span];
                float pressure=.27f*Sample(field,i,fx,y-iy)+.73f*Sample(broad,i,fx,y-iy);
                if (pressure < .5f/255f) continue;
                int index = row*Size + ((cx+dx) & (Size-1));
                pixels[index].a = (byte)Mathf.Max(pixels[index].a, Mathf.RoundToInt(255*Mathf.Clamp01(pressure)));
            }
        }
    }

    void Draw(TearProfile s, bool update = true)
    {
        float centerU = U(s.point);
        int cx = Mathf.RoundToInt(centerU * Size), cy = Row(s.point);
        int start = s.point.w > 0 ? Size : 0;
        // Include the full pressure blur outside the irregular contour, while
        // staying inside the 241-sample field and the wrapped atlas width.
        float reach = Mathf.Min(.117f, s.width + .039f);
        int dx = Mathf.Min(Size / 2, Mathf.CeilToInt(reach * Size / s.circumference));
        int y0 = Mathf.Max(start, cy - 174), y1 = Mathf.Min(start + Size - 1, cy + 174);
        var region = new RectInt((cx - dx) & (Size - 1), y0, 2 * dx, y1 - y0 + 1);
        if (update && Count > 1)
        {
            int length = region.width * region.height;
            if (undoPixels == null || undoPixels.Length < length)
                undoPixels = new Color32[length];
            CopyUndoRegion(region, false);
            undoRegion = region;
        }
        for (int row = y0; row <= y1; row++)
        {
            float y = (row - start + .5f) / Size - s.point.y;
            int sign = y < 0 ? -1 : 1;
            float tipHeight = s.TipHeight(sign);
            float end = Mathf.Abs(y) - tipHeight;
            // Beyond the rim only dropped stitches can write a texel.
            bool runs = s.pattern != KnitPattern.Net && end > -.038f && end < .117f;
            if (!runs && end > .00211f) continue;
            float center = s.Center(y);
            float leftWidth = s.HalfWidth(y, -1), right = s.HalfWidth(y, 1);
            // Dropped stitches follow the wale. Cross threads sag between intact columns.
            float track = s.Center(sign * tipHeight) + .035f * end * Mathf.Sin(s.phase) + .0007f * Mathf.Sin(82 * end + s.phase);
            float lo = center - leftWidth - .00211f, hi = center + right + .00211f;
            if (runs)
            {
                lo = Mathf.Min(lo, track - s.width);
                hi = Mathf.Max(hi, track + s.width);
            }
            int firstColumn = Mathf.Max(cx-dx, Mathf.FloorToInt((centerU + lo/s.circumference)*Size)-1);
            int last = Mathf.Min(cx+dx, Mathf.CeilToInt((centerU + hi/s.circumference)*Size)+1);
            float wave = .21f * Mathf.Sin(96 * y + s.phase);
            float sag = .33f * Mathf.Sin(y * 131);
            // Several adjacent texels belong to the same dropped stitch.
            int lastLane = int.MinValue;
            float length = 0, entry = 0;
            for (int col = firstColumn; col < last; col++)
            {
                float x = ((col + .5f) / Size - centerU) * s.circumference;
                float horizontal = x - center;
                float edge = Mathf.Max(end, Mathf.Abs(horizontal) - (horizontal < 0 ? leftWidth : right));
                float hole = Mathf.Clamp01(.5f - edge / .00115f);
                float rim = Mathf.Clamp01(1 - Mathf.Abs(edge - .00045f) / .00165f);
                float thread = 0;
                if (runs && Mathf.Abs(x - track) < s.width)
                {
                    float column = (x - track) / .00165f;
                    column += .12f * Mathf.Sin(column * 1.7f + y * 54) + wave;
                    int lane = Mathf.RoundToInt(column);
                    if (lane != lastLane)
                    {
                        lastLane = lane;
                        length = s.RunLength(lane, sign);
                        float origin = -.029f + .019f * TearProfile.Random01(lane, sign + s.noiseSeed + 93);
                        entry = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(origin, origin + .014f, end));
                    }
                    if (length > .005f && end < length)
                    {
                        float across = column - lane;
                        float course = y * 294 + .35f * across * across + .19f * Mathf.Sin(2 * column + s.phase) + sag;
                        float snag = TearProfile.Random01(lane, Mathf.FloorToInt(course) + s.noiseSeed);
                        float warp = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.17f, .49f, Mathf.Abs(across)));
                        float weft = Mathf.Clamp01(1 - Mathf.Abs(Mathf.Repeat(course, 1) - .5f) * 4.7f);
                        float fade = entry * Mathf.Clamp01((length - end) / .011f);
                        weft *= snag < .17f ? .05f : 1;
                        warp *= .73f + .27f * snag;
                        thread = Mathf.Max(warp, weft) * fade * (1 - hole);
                        hole = Mathf.Max(hole, (.46f - .42f * Mathf.Max(warp, weft)) * fade * (1 - .48f * Mathf.Clamp01(end / length)));
                        rim *= 1 - fade;
                    }
                }

                if (hole <= 0 && rim <= 0 && thread == 0)
                    continue;
                int index = row * Size + (col & (Size - 1));
                Color32 old = pixels[index];
                byte missing = (byte)Mathf.Max(old.r, Mathf.RoundToInt(255 * hole));
                pixels[index] = new Color32(missing, (byte)Mathf.Max(old.g, 255 * rim), (byte)Mathf.Max(old.b, 255 * thread), old.a);
            }
        }

        UpdatePressure(s, cx, cy, start, dx);
        if (update)
            UploadRegion(region);
    }

    void CopyUndoRegion(RectInt bounds, bool restore)
    {
        int first = Mathf.Min(bounds.width, Size - bounds.x);
        int wrapped = bounds.width - first;
        for (int y = 0; y < bounds.height; y++)
        {
            int row = (bounds.y + y) * Size, stored = y * bounds.width;
            if (restore)
            {
                Array.Copy(undoPixels, stored, pixels, row + bounds.x, first);
                if (wrapped > 0) Array.Copy(undoPixels, stored + first, pixels, row, wrapped);
            }
            else
            {
                Array.Copy(pixels, row + bounds.x, undoPixels, stored, first);
                if (wrapped > 0) Array.Copy(pixels, row, undoPixels, stored + first, wrapped);
            }
        }
    }

    void UploadRegion(RectInt bounds)
    {
        int first = Mathf.Min(bounds.width, Size - bounds.x);
        Region(bounds.x, bounds.y, first, bounds.height);
        if (first < bounds.width)
            Region(0, bounds.y, bounds.width - first, bounds.height);
    }

    void FinishRegionUpload()
    {
        if (atlas)
            atlas.GenerateMips();
        else
            upload.Apply(true, false);
    }

    void Region(int x, int y, int w, int h)
    {
        for (int ty = y / TileSize * TileSize; ty < y + h; ty += TileSize)
            for (int tx = x / TileSize * TileSize; tx < x + w; tx += TileSize)
            {
                for (int i = 0; i < TileSize; i++)
                    Array.Copy(pixels, (ty + i) * Size + tx, tile, i * TileSize, TileSize);
                if (atlas)
                {
                    upload.SetPixels32(tile);
                    upload.Apply(false, false);
                    Graphics.CopyTexture(upload, 0, 0, 0, 0, TileSize, TileSize, atlas, 0, 0, tx, ty);
                }
                else
                    upload.SetPixels32(tx, ty, TileSize, TileSize, tile);
            }
    }

    public void Dispose()
    {
        if (previous)
        {
            previous.Release();
            UnityEngine.Object.Destroy(previous);
        }

        if (atlas)
        {
            atlas.Release();
            UnityEngine.Object.Destroy(atlas);
        }

        UnityEngine.Object.Destroy(upload);
    }
}
