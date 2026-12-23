using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Refine the bind mesh before baking picking and cloth data. All render passes,
// ray hits, and yarn roots then use the same curved leg surface.
internal static class StockingSubdivision
{
    const float HemLow = .13f, HemHigh = .81f, HemSpacing = .004f;
    struct Vertex
    {
        public Vector3 position, normal, shapeNormal;
        public Vector4 tangent;
        public Vector2 uv, uv2;
        public Color color;
        public BoneWeight skin;
        public float side;
    }

    static Vector3Int WeldKey(Vector3 p) => Vector3Int.RoundToInt(p * 100000f);
    static BoneWeight Blend(BoneWeight a, BoneWeight b, float[] weights, float blend = .5f)
    {
        Array.Clear(weights, 0, weights.Length);
        void Add(BoneWeight w, float amount)
        {
            weights[w.boneIndex0] += w.weight0 * amount;
            weights[w.boneIndex1] += w.weight1 * amount;
            weights[w.boneIndex2] += w.weight2 * amount;
            weights[w.boneIndex3] += w.weight3 * amount;
        }

        Add(a, 2 * (1 - blend));
        Add(b, 2 * blend);
        return NormalizeFour(weights);
    }

    internal static BoneWeight NormalizeFour(float[] weights)
    {
        float Take(out int index)
        {
            index = 0;
            for (int i = 1; i < weights.Length; i++)
                if (weights[i] > weights[index])
                    index = i;
            float value = weights[index];
            weights[index] = 0;
            return value;
        }

        float w0 = Take(out int i0), w1 = Take(out int i1), w2 = Take(out int i2), w3 = Take(out int i3);
        float sum = w0 + w1 + w2 + w3;
        return new BoneWeight
        {
            boneIndex0 = i0,
            boneIndex1 = i1,
            boneIndex2 = i2,
            boneIndex3 = i3,
            weight0 = w0 / sum,
            weight1 = w1 / sum,
            weight2 = w2 / sum,
            weight3 = w3 / sum
        };
    }

    static List<int> Refine(List<Vertex> vertices, List<int> source, float[] weights, int pass, bool vertical = false, bool refineSkirt = true)
    {
        var cache = new Dictionary<(int, int), int>();
        var result = new List<int>(source.Count * 2);
        int Mid(int i, int j)
        {
            var key = (Math.Min(i, j), Math.Max(i, j));
            if (cache.TryGetValue(key, out int index))
                return index;
            Vertex a = vertices[i], b = vertices[j];
            Vector3 edge = b.position - a.position;
            Vector3 center = (a.position + b.position) * .5f;
            float blend = .5f;
            bool skirt = refineSkirt && a.side == 0 && b.side == 0 && center.y>.63f && center.y<GarmentLayout.Waist && Mathf.Abs(center.x)<.29f;
            if (vertical)
            {
                // Resolve the cuff pressure along the leg without subdividing
                // horizontal ring edges or the rest of the character.
                float low = Mathf.Max(HemLow, Mathf.Min(a.position.y, b.position.y));
                float high = Mathf.Min(HemHigh, Mathf.Max(a.position.y, b.position.y));
                if (a.side == 0 || a.side != b.side || high - low <= HemSpacing) return -1;
                // A crossing edge first gets a shared sample on the boundary;
                // a centre-only test would leave a coarse triangle inside it.
                if (center.y < HemLow || center.y > HemHigh)
                {
                    float height = Mathf.Clamp(center.y, HemLow, HemHigh);
                    blend = (height - a.position.y) / edge.y;
                    center = a.position * (1 - blend) + b.position * blend;
                    center.y = height;
                }
            }
            else
            {
                if (!skirt && pass > 2) return -1;
                float spacing = pass == 2 ? .006f : .012f;
                if (skirt ? edge.sqrMagnitude < .011f*.011f :
                    (a.side == 0 || a.side != b.side || center.y < .132f || center.y > .808f || edge.sqrMagnitude < spacing*spacing))
                    return -1;
            }
            // Cubic Hermite midpoint with tangents projected into both end planes.
            // Weld the curvature normals but keep UVs and outline tangents per seam.
            Vector3 bend = (Vector3.Dot(edge, b.shapeNormal) * b.shapeNormal - Vector3.Dot(edge, a.shapeNormal) * a.shapeNormal) * .125f;
            if (blend != .5f)
                bend = blend * (1 - blend) * (blend * Vector3.Dot(edge, b.shapeNormal) * b.shapeNormal
                     - (1 - blend) * Vector3.Dot(edge, a.shapeNormal) * a.shapeNormal);
            float fade = skirt ? 0 : Mathf.InverseLerp(.132f, .19f, center.y) * Mathf.InverseLerp(.808f, .76f, center.y);
            Vector3 tangent = ((Vector3)(a.tangent + b.tangent)).normalized;
            index = vertices.Count;
            vertices.Add(new Vertex { position = center + Vector3.ClampMagnitude(bend, edge.magnitude * .12f) * fade, shapeNormal = (a.shapeNormal + b.shapeNormal).normalized, normal = (a.normal + b.normal).normalized, tangent = new Vector4(tangent.x, tangent.y, tangent.z, a.tangent.w), uv = (a.uv + b.uv) * .5f, uv2 = (a.uv2 + b.uv2) * .5f, color = (a.color + b.color) * .5f, side = a.side, skin = Blend(a.skin, b.skin, weights) });
            // Keep the existing midpoint path unchanged. Only transition
            // samples need attributes at a different edge fraction.
            if (blend != .5f)
            {
                var v = vertices[index];
                v.shapeNormal = (a.shapeNormal * (1 - blend) + b.shapeNormal * blend).normalized;
                v.normal = (a.normal * (1 - blend) + b.normal * blend).normalized;
                tangent = ((Vector3)(a.tangent * (1 - blend) + b.tangent * blend)).normalized;
                v.tangent = new Vector4(tangent.x, tangent.y, tangent.z, a.tangent.w);
                v.uv = a.uv * (1 - blend) + b.uv * blend;
                v.uv2 = a.uv2 * (1 - blend) + b.uv2 * blend;
                v.color = a.color * (1 - blend) + b.color * blend;
                v.skin = Blend(a.skin, b.skin, weights, blend);
                vertices[index] = v;
            }
            cache.Add(key, index);
            return index;
        }

        void Face(int a, int b, int c)
        {
            result.Add(a);
            result.Add(b);
            result.Add(c);
        }

        // Split shared edges consistently even on the boundary of the refined region.
        void Partial(int a, int b, int c, int ab, int ca)
        {
            Face(ab, b, c);
            if (ca < 0)
                Face(a, ab, c);
            else
            {
                Face(a, ab, ca);
                Face(c, ca, ab);
            }
        }

        for (int i = 0; i < source.Count; i += 3)
        {
            int a = source[i], b = source[i + 1], c = source[i + 2];
            int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            if (ab >= 0 && bc >= 0 && ca >= 0)
            {
                Face(a, ab, ca);
                Face(ab, b, bc);
                Face(ca, bc, c);
                Face(ab, bc, ca);
            }
            else if (ab >= 0 && bc < 0)
                Partial(a, b, c, ab, ca);
            else if (bc >= 0 && ca < 0)
                Partial(b, c, a, bc, ab);
            else if (ca >= 0 && ab < 0)
                Partial(c, a, b, ca, bc);
            else
                Face(a, b, c);
        }

        return result;
    }

    public static Mesh Create(Mesh source, Vector4[] leg, int submesh = -1,
        float thighStart = float.PositiveInfinity, bool refine = true)
    {
        var p = source.vertices;
        var n = source.normals;
        var tangents = source.tangents;
        var uv = source.uv;
        var uv2 = source.uv2;
        var colors = source.colors32;
        var skin = source.boneWeights;
        var smooth = new Dictionary<Vector3Int, Vector3>();
        for (int i = 0; i < p.Length; i++)
        {
            var key = WeldKey(p[i]);
            smooth.TryGetValue(key, out Vector3 sum);
            // A hard cap can share the thigh rim with the side wall. Averaging
            // their opposing normals bends the whole next span inward. Use the
            // wall plane for both copies so the refined seam stays watertight.
            // Lighting normals, UVs and bone weights remain independent.
            if (p[i].y >= thighStart && leg[i].w != 0 && Vector3.Dot(sum, n[i]) < 0)
                smooth[key] = Mathf.Abs(n[i].y) < Mathf.Abs(sum.normalized.y) ? n[i] : sum;
            else
                smooth[key] = sum + n[i];
        }

        var vertices = new List<Vertex>(p.Length);
        for (int i = 0; i < p.Length; i++)
            vertices.Add(new Vertex { position = p[i], normal = n[i], shapeNormal = smooth[WeldKey(p[i])].normalized, tangent = tangents[i], uv = uv[i], uv2 = uv2[i], color = colors[i], skin = skin[i], side = leg[i].w });
        // Repeated leg triangles otherwise blend the same transparent fold twice.
        // Rotate indices to a common start while preserving winding and UV splits.
        var indices = submesh < 0 ? source.triangles : source.GetTriangles(submesh);
        var triangles = new List<int>(indices.Length);
        var seen = new HashSet<(int, int, int)>();
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            if (leg[a].w != 0 && leg[b].w == leg[a].w && leg[c].w == leg[a].w)
            {
                var key = a < b && a < c ? (a,b,c) : b < c ? (b,c,a) : (c,a,b);
                if (!seen.Add(key)) continue;
            }
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
        var weights = new float[source.bindposes.Length];
        for (int pass = 0; refine && pass < 4; pass++)
            triangles = Refine(vertices, triangles, weights, pass, false, submesh < 0);
        // Refine only the longitudinal span after the original curvature passes.
        // The shared-edge cache also stitches partial triangles at both limits.
        for (int pass = 0; refine && pass < 8; ++pass)
        {
            int before = vertices.Count;
            triangles = Refine(vertices, triangles, weights, pass, true);
            if (vertices.Count == before) break;
        }
        var result = new Mesh
        {
            name = "BodySmooth",
            indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
        };
        result.SetVertices(vertices.ConvertAll(v => v.position));
        result.SetNormals(vertices.ConvertAll(v => v.normal));
        result.SetTangents(vertices.ConvertAll(v => v.tangent));
        result.SetUVs(0, vertices.ConvertAll(v => v.uv));
        result.SetUVs(1, vertices.ConvertAll(v => v.uv2));
        result.SetUVs(2, vertices.ConvertAll(v => v.side == 0 ? Vector4.zero : new Vector4(v.position.x, v.position.y, v.position.z, v.side)));
        result.SetColors(vertices.ConvertAll(v => (Color32)v.color));
        result.bindposes = source.bindposes;
        result.boneWeights = vertices.ConvertAll(v => v.skin).ToArray();
        if (submesh < 0) result.SetTriangles(triangles, 0);
        else
        {
            result.subMeshCount = source.subMeshCount;
            for (int i=0;i<source.subMeshCount;i++)
                if (i == submesh) result.SetTriangles(triangles,i);
                else result.SetTriangles(source.GetTriangles(i),i);
        }
        return result;
    }
}
