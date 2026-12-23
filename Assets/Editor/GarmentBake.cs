using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

internal static class GarmentBake
{
    const string Dir = "Assets/AssetsRaw/KeQin/Idle/";
    static Transform Child(Transform parent, string name, Vector3 position)
    {
        var t = parent.Find(name);
        if (!t)
        {
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
        }

        t.position = position;
        t.rotation = Quaternion.identity;
        return t;
    }

    static BoneWeight Pair(int a, int b, float t)
    {
        t = Mathf.Clamp01(t);
        return t > .5f ? new BoneWeight
        {
            boneIndex0 = b,
            boneIndex1 = a,
            weight0 = t,
            weight1 = 1 - t
        }

        : new BoneWeight
        {
            boneIndex0 = a,
            boneIndex1 = b,
            weight0 = 1 - t,
            weight1 = t
        };
    }

    static BoneWeight Hem(Vector3 p, int first)
    {
        float u = GarmentLayout.Column(p), v = GarmentLayout.Row(p);
        int i = (int)u, j = Math.Min((int)v, GarmentLayout.Rows - 2);
        u -= i;
        v -= j;
        var w = new[]
        {
            (first + GarmentLayout.Index(i, j), (1 - u) * (1 - v)),
            (first + GarmentLayout.Index(i + 1, j), u * (1 - v)),
            (first + GarmentLayout.Index(i, j + 1), (1 - u) * v),
            (first + GarmentLayout.Index(i + 1, j + 1), u * v)
        };
        Array.Sort(w, (a, b) => b.Item2.CompareTo(a.Item2));
        return new BoneWeight
        {
            boneIndex0 = w[0].Item1,
            weight0 = w[0].Item2,
            boneIndex1 = w[1].Item1,
            weight1 = w[1].Item2,
            boneIndex2 = w[2].Item1,
            weight2 = w[2].Item2,
            boneIndex3 = w[3].Item1,
            weight3 = w[3].Item2
        };
    }

    sealed class ThighSample
    {
        public Vector3 position;
        public readonly List<int> vertices = new List<int>(2);
        public float hip;
    }

    internal static void SmoothUpperThighSkin(Vector3[] vertices, IList<Vector4> coordinates,
        BoneWeight[] weights, int hips, int rightThigh, int leftThigh)
    {
        // The authored hip influence starts abruptly across the outer thigh.
        // Filter just the two-bone transition, using a distance in bind space
        // so the result does not depend on triangle density or UV seams.
        const float lower = .631f, upper = .825f, fade = .037f;
        const float sigma = .022f, radius = sigma * 2.35f;
        const float inverseVariance = -.5f / (sigma * sigma);
        foreach (int side in new[] { -1, 1 })
        {
            int thigh = side < 0 ? rightThigh : leftThigh;
            var welded = new Dictionary<Vector3Int, ThighSample>();
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                if (coordinates[i].w != side || p.y <= lower - radius || p.y >= upper + radius)
                    continue;
                BoneWeight w = weights[i];
                bool IsPair(int bone, float weight) => weight <= 0 || bone == hips || bone == thigh;
                if (!IsPair(w.boneIndex0, w.weight0) || !IsPair(w.boneIndex1, w.weight1) ||
                    !IsPair(w.boneIndex2, w.weight2) || !IsPair(w.boneIndex3, w.weight3))
                    continue;
                float hip = (w.boneIndex0 == hips ? w.weight0 : 0) + (w.boneIndex1 == hips ? w.weight1 : 0)
                          + (w.boneIndex2 == hips ? w.weight2 : 0) + (w.boneIndex3 == hips ? w.weight3 : 0);
                var key = Vector3Int.RoundToInt(p * 100000f);
                if (!welded.TryGetValue(key, out ThighSample sample))
                {
                    sample = new ThighSample { position = p };
                    welded.Add(key, sample);
                }
                sample.vertices.Add(i);
                sample.hip += hip;
            }

            var samples = new List<ThighSample>(welded.Values);
            samples.Sort((a, b) => a.position.y.CompareTo(b.position.y));
            foreach (var sample in samples) sample.hip /= sample.vertices.Count;
            int first = 0;
            foreach (var center in samples)
            {
                float y = center.position.y;
                if (y <= lower || y >= upper) continue;
                float envelope = Mathf.SmoothStep(0, 1,
                    Mathf.Min(Mathf.InverseLerp(lower, lower + fade, y), Mathf.InverseLerp(upper, upper - fade, y)));
                while (samples[first].position.y < y - radius) first++;
                float sum = 0, total = 0;
                for (int j = first; j < samples.Count && samples[j].position.y <= y + radius; j++)
                {
                    var other = samples[j];
                    float distanceSquared = (other.position - center.position).sqrMagnitude;
                    if (distanceSquared > radius * radius) continue;
                    float influence = Mathf.Exp(distanceSquared * inverseVariance);
                    total += influence;
                    sum += other.hip * influence;
                }

                float hip = Mathf.Clamp01(Mathf.Lerp(center.hip, sum / total, envelope));
                var skin = Pair(thigh, hips, hip);
                foreach (int vertex in center.vertices) weights[vertex] = skin;
            }
        }
    }

    // The sleeve joint is a child of the forearm. Give it a share of the
    // forearm influence so bending the wrist keeps the authored hand weights.
    static void BindSleeves(Vector3[] positions, BoneWeight[] skin, List<Transform> bones)
    {
        float Fade(float lo, float hi, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(lo, hi, x));
        var mix = new float[bones.Count];
        foreach (string side in new[] { "L", "R" })
        {
            int Id(string joint) => bones.FindIndex(t => t.name == joint + side);
            int upper = Id("Arm"), forearm = Id("Elbow"), hand = Id("Hand"), sleeve = Id("Sleeve");
            Vector3 elbow = bones[forearm].position, wrist = bones[hand].position;
            Vector3 axis = (wrist - bones[upper].position).normalized;
            float sign = side == "L" ? 1 : -1;
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 p = positions[i];
                float x = sign * p.x;
                if (x <= .20f || Mathf.Abs(p.y - 1.08f) >= .22f || Mathf.Abs(p.z) >= .105f) continue;
                var source = skin[i];
                Array.Clear(mix, 0, mix.Length);
                mix[source.boneIndex0] += source.weight0;
                mix[source.boneIndex1] += source.weight1;
                mix[source.boneIndex2] += source.weight2;
                mix[source.boneIndex3] += source.weight3;
                float armTotal = mix[upper] + mix[forearm];
                if (armTotal <= 0) continue;

                // Spread the fold across the elbow. The palm and finger joints
                // keep their own motion as the remaining forearm weight fades.
                float t = Vector3.Dot(p - elbow, axis);
                const float elbowWidth = .073f;
                float elbowBlend = 1 - Fade(elbowWidth - .005f, elbowWidth + .025f, Mathf.Abs(t));
                float toForearm = (armTotal * Fade(-elbowWidth, elbowWidth, t) - mix[forearm]) * elbowBlend;
                mix[upper] -= toForearm;
                mix[forearm] += toForearm;
                float toHand = mix[forearm] * Fade(.016f, .05f, Vector3.Dot(p - wrist, axis));
                mix[forearm] -= toHand;
                mix[hand] += toHand;

                float free = Mathf.Max(Mathf.InverseLerp(-.012f, -.053f, p.z),
                    .46f * Mathf.Clamp01(1 - Mathf.Abs(x - .369f) / .036f));
                free *= Fade(.298f, .320f, x) * (1 - Fade(.392f, .411f, x))
                    * Fade(.945f, .961f, p.y) * (1 - Fade(1.118f, 1.136f, p.y));
                float toSleeve = free * mix[forearm];
                if (toForearm == 0 && toHand == 0 && toSleeve == 0) continue;
                mix[forearm] -= toSleeve;
                mix[sleeve] += toSleeve;
                skin[i] = StockingSubdivision.NormalizeFour(mix);
            }
        }
    }

    public static void Bind(GameObject root, Mesh body)
    {
        var br = root.transform.Find("body").GetComponent<SkinnedMeshRenderer>();
        var hr = root.transform.Find("hair").GetComponent<SkinnedMeshRenderer>();
        var baseMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "body.asset");
        var original = br.bones.Take(baseMesh.bindposes.Length).ToList();
        Transform Bone(string n) => original.First(t => t.name == n);
        var cloth = new List<Transform>(original);
        var grid = Child(Bone("Hips"), "HemGrid", Vector3.zero);
        for (int j = 0; j < GarmentLayout.Rows; j++)
            for (int i = 0; i < GarmentLayout.Columns; i++)
                cloth.Add(Child(grid, "Hem" + GarmentLayout.Index(i, j), GarmentLayout.Rest(i, j)));
        foreach (int side in new[]
        {
            1,
            -1
        }

        )
        {
            string s = side > 0 ? "L" : "R";
            cloth.Add(Child(Bone("Head"), "Ornament" + s, new Vector3(side * .075f, 1.448f, -.074f)));
        }

        foreach (int side in new[]
        {
            1,
            -1
        }

        )
            cloth.Add(Child(Bone("Spine"), "Sash" + (side > 0 ? "L" : "R"), new Vector3(side * .066f, 1.015f, .113f)));
        var coords = new List<Vector4>();
        body.GetUVs(2, coords);
        var vertices = body.vertices;
        var weights = body.boneWeights;
        var hairSource = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "hair.asset");
        var bodice = new BodiceSkinning(cloth, baseMesh, hairSource);
        bodice.Smooth(vertices, weights);
        var under = UnderDress(vertices, body.triangles);
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 p = vertices[i];
            // Extend the stocking under the new leg openings, over the shorts
            // painted into the original atlas. The centre seam sits under the lining.
            if (under[i] && p.y > .79f)
                coords[i] = new Vector4(p.x,p.y,p.z,p.x < 0 ? -1 : 1);
            if (under[i] && p.y > .825f)
            {
                weights[i] = Pair(original.IndexOf(Bone("Hips")), original.IndexOf(Bone("Spine")), Mathf.InverseLerp(.85f, 1.02f, p.y));
            }
            else if (!under[i] && p.y > .63f && p.y < GarmentLayout.Waist && Mathf.Abs(p.x) < .29f)
            {
                weights[i] = Hem(p, original.Count);
                coords[i] = new Vector4(p.x, p.y, p.z, 2);
            }
            else if (p.y > 1.26f && p.z < -.065f && Mathf.Abs(p.x) > .034f)
                weights[i] = Pair(original.IndexOf(Bone("Head")), cloth.Count - (p.x > 0 ? 4 : 3), Mathf.InverseLerp(.035f, .10f, Mathf.Abs(p.x)));
            else if (!under[i] && p.y >= GarmentLayout.Waist && p.y < 1.09f && p.z > .082f && Mathf.Abs(p.x) < .16f)
            {
                float amount = Mathf.InverseLerp(.955f, .994f, p.y) * Mathf.InverseLerp(1.09f, 1.035f, p.y) * Mathf.InverseLerp(0, .035f, Mathf.Abs(p.x));
                amount *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.082f, .105f, p.z));
                weights[i] = bodice.AddSash(weights[i], cloth.Count - (p.x > 0 ? 2 : 1), amount);
            }
        }

        SmoothUpperThighSkin(vertices, coords, weights, original.IndexOf(Bone("Hips")),
            original.IndexOf(Bone("ThighR")), original.IndexOf(Bone("ThighL")));
        body.SetUVs(2, coords);
        body.boneWeights = weights;
        body.bindposes = cloth.Select(t => t.worldToLocalMatrix).ToArray();
        br.sharedMesh = WardrobeBake.Save(body, Dir + "BodySmooth.asset");
        // Each hem vertex interpolates four grid corners. Truncating to two
        // influences on WebGL creates discontinuities along weight boundaries.
        br.quality = SkinQuality.Bone4;
        br.bones = cloth.ToArray();
        br.localBounds = new Bounds(new Vector3(0, .82f, 0), new Vector3(2, 2, 2));
        var hair = UnityEngine.Object.Instantiate(hairSource);
        hair.name = "HairInteractive";
        var hb = new List<Transform>(original);
        foreach (int side in new[]
        {
            1,
            -1
        }

        )
        {
            string s = side > 0 ? "L" : "R";
            hb.Add(Child(Bone("Head"), "Fringe" + s, new Vector3(side * .055f, 1.49f, .075f)));
            hb.Add(Child(Bone("Head"), "SideLock" + s, new Vector3(side * .09f, 1.42f, .053f)));
            hb.Add(Child(Bone("Elbow" + s), "Sleeve" + s, new Vector3(side * .34f, 1.05f, 0)));
        }

        vertices = hair.vertices;
        weights = hair.boneWeights;
        bodice.Smooth(vertices, weights);
        BindSleeves(vertices, weights, hb);
        hair.boneWeights = weights;
        RibbonRigBake.Bind(root, hair, hb);
        hr.sharedMesh = WardrobeBake.Save(hair, Dir + "HairInteractive.asset");
        hr.quality = SkinQuality.Bone4;
        hr.bones = hb.ToArray();
        hr.localBounds = br.localBounds;
        Briefs(root, original, br.sharedMesh, under);
        InnerSkirt(root, br, coords);
    }

    static void InnerSkirt(GameObject root, SkinnedMeshRenderer outer, List<Vector4> coords)
    {
        var t = Child(root.transform, "InnerSkirt", Vector3.zero);
        t.gameObject.layer = 6;
        var r = t.GetComponent<SkinnedMeshRenderer>();
        if (!r)
            r = t.gameObject.AddComponent<SkinnedMeshRenderer>();
        var source = outer.sharedMesh;
        var p = source.vertices;
        var n = source.normals;
        var skin = source.boneWeights;
        var ids = source.triangles;
        var map = new Dictionary<int, int>();
        var v = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var weights = new List<BoneWeight>();
        var faces = new List<int>();
        int Inside(int i)
        {
            if (map.TryGetValue(i, out int index))
                return index;
            map[i] = index = v.Count;
            v.Add(p[i] - .0012f * n[i]);
            normals.Add(-n[i]);
            weights.Add(skin[i]);
            uv.Add(new Vector2(-2, 1));
            return index;
        }

        for (int i = 0; i < ids.Length; i += 3)
        {
            int a = ids[i], b = ids[i + 1], c = ids[i + 2];
            if (coords[a].w < 1.5f && coords[b].w < 1.5f && coords[c].w < 1.5f)
                continue;
            faces.Add(Inside(c));
            faces.Add(Inside(b));
            faces.Add(Inside(a));
        }

        var m = new Mesh
        {
            name = "InnerSkirt"
        };
        m.SetVertices(v);
        m.SetNormals(normals);
        m.SetUVs(0, uv);
        m.bindposes = source.bindposes;
        m.boneWeights = weights.ToArray();
        m.SetTriangles(faces, 0);
        r.sharedMesh = WardrobeBake.Save(m, Dir + "InnerSkirt.asset");
        r.quality = outer.quality;
        r.bones = outer.bones;
        r.rootBone = outer.rootBone;
        r.localBounds = outer.localBounds;
        r.sharedMaterial = root.transform.Find("Lining").GetComponent<SkinnedMeshRenderer>().sharedMaterial;
    }

    internal static int[] RibbonSides(Vector3[] vertices, int[] triangles)
    {
        var components = Components(vertices, triangles, 1.16f);
        var sides = new int[vertices.Length];
        foreach (var group in Enumerable.Range(0, vertices.Length).GroupBy(i => components[i]))
        {
            if (!group.Any(i => vertices[i].z < -.34f))
                continue;
            int side = group.OrderByDescending(i => vertices[i].y).Take(12).Average(i => vertices[i].x) > 0 ? 1 : -1;
            foreach (int i in group)
                sides[i] = side;
        }

        return sides;
    }

    // The skirt and the covered hips overlap in space. Follow welded topology
    // from the shoes up to the waist to distinguish them even at UV seams.
    static int[] Components(Vector3[] p, int[] triangles, float ceiling)
    {
        var parent = Enumerable.Range(0, p.Length).ToArray();
        int Root(int i)
        {
            while (parent[i] != i)
                i = parent[i];
            return i;
        }

        var welded = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < p.Length; i++)
        {
            var key = Vector3Int.RoundToInt(p[i] * 100000);
            if (welded.TryGetValue(key, out int j))
                parent[i] = j;
            else
                welded.Add(key, i);
        }

        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (Mathf.Max(p[a].y, Mathf.Max(p[b].y, p[c].y)) > ceiling)
                continue;
            parent[Root(b)] = Root(a);
            parent[Root(c)] = Root(a);
        }

        return Enumerable.Range(0, p.Length).Select(Root).ToArray();
    }

    static bool[] UnderDress(Vector3[] p, int[] triangles)
    {
        var component = Components(p, triangles, .985f);
        var legs = new HashSet<int>();
        for (int i = 0; i < p.Length; i++)
            if (p[i].y < .10f)
                legs.Add(component[i]);
        return Enumerable.Range(0, p.Length).Select(i => legs.Contains(component[i])).ToArray();
    }

    static void Briefs(GameObject root, List<Transform> bones, Mesh source, bool[] under)
    {
        var t = Child(root.transform, "Lining", Vector3.zero);
        t.gameObject.layer = 6;
        var renderer = t.GetComponent<SkinnedMeshRenderer>();
        if (!renderer)
            renderer = t.gameObject.AddComponent<SkinnedMeshRenderer>();

        // Cut the garment directly from the hip triangles. Preserve each face's
        // interpolation through the inner thigh instead of spanning the gap.
        const float waist = .963f, hem = .841f, clearance = .00042f;
        var points = source.vertices;
        var normals = source.normals;
        var indices = source.triangles;
        int hips = bones.FindIndex(b => b.name == "Hips");
        int spine = bones.FindIndex(b => b.name == "Spine");
        var vertices = new List<Vector3>();
        var shading = new List<Vector3>();
        var uv = new List<Vector2>();
        var panel = new List<Vector2>();
        var weights = new List<BoneWeight>();
        var triangles = new List<int>();
        var shared = new Dictionary<Vector3Int,int>();
        var smooth = new Dictionary<Vector3Int,Vector3>();
        Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p*1000000);
        for (int i=0; i<points.Length; i++)
        {
            if (!under[i]) continue;
            var key = Key(points[i]);
            smooth.TryGetValue(key,out var sum);
            smooth[key] = sum + normals[i];
        }

        float Opening(Vector3 p)
        {
            float front = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.025f,.11f,p.z));
            float side = Mathf.Abs(p.x)/.132f;
            return p.y - (hem + Mathf.Lerp(.052f,.079f,front)*Mathf.Pow(side,1.55f));
        }

        // Store barycentrics while clipping so newly cut edges retain the same
        // smooth normals and hip/spine blend as the underlying skin.
        var sourceWeights = source.boneWeights;
        float SpineWeight(int index)
        {
            var w = sourceWeights[index];
            return (w.boneIndex0 == spine ? w.weight0 : 0) + (w.boneIndex1 == spine ? w.weight1 : 0);
        }

        var polygon = new List<Vector3>(6);
        var clipped = new List<Vector3>(6);
        for (int i=0; i<indices.Length; i+=3)
        {
            int a=indices[i], b=indices[i+1], c=indices[i+2];
            if (!under[a] || !under[b] || !under[c]) continue;
            Vector3 pa=points[a], pb=points[b], pc=points[c];
            if (Mathf.Max(pa.y,Mathf.Max(pb.y,pc.y)) < hem ||
                Mathf.Min(pa.y,Mathf.Min(pb.y,pc.y)) > waist) continue;
            Vector3 Point(Vector3 w) => pa*w.x + pb*w.y + pc*w.z;
            Vector3 na=smooth[Key(pa)].normalized, nb=smooth[Key(pb)].normalized, nc=smooth[Key(pc)].normalized;
            var blend = new Vector3(SpineWeight(a),SpineWeight(b),SpineWeight(c));

            int Add(Vector3 w)
            {
                var p = Point(w);
                var key = Key(p);
                if (shared.TryGetValue(key,out int id)) return id;
                var n = (na*w.x + nb*w.y + nc*w.z).normalized;
                id = vertices.Count;
                shared.Add(key,id);
                vertices.Add(p + clearance*n);
                shading.Add(n);
                weights.Add(Pair(hips,spine,Vector3.Dot(blend,w)));
                uv.Add(new Vector2(p.x,Mathf.Max(0,Opening(p))));
                panel.Add(new Vector2(waist-p.y,p.z));
                return id;
            }

            void Cut(Vector3 x,Vector3 y,Vector3 z)
            {
                polygon.Clear();
                polygon.Add(x); polygon.Add(y); polygon.Add(z);
                for (int plane=0; plane<2 && polygon.Count>0; plane++)
                {
                    float Distance(Vector3 w) => plane==0 ? Opening(Point(w)) : waist-Point(w).y;
                    clipped.Clear();
                    var last = polygon[polygon.Count-1];
                    float d = Distance(last);
                    foreach (var next in polygon)
                    {
                        float e = Distance(next);
                        if ((d<0)!=(e<0))
                            clipped.Add(Vector3.Lerp(last,next,d/(d-e)));
                        if (e>=0) clipped.Add(next);
                        last=next;
                        d=e;
                    }
                    (polygon,clipped) = (clipped,polygon);
                }
                if (polygon.Count<3) return;
                int first=Add(polygon[0]), prev=Add(polygon[1]);
                for (int j=2; j<polygon.Count; j++)
                {
                    int next=Add(polygon[j]);
                    if (first!=prev && prev!=next && next!=first)
                    {
                        triangles.Add(first);
                        triangles.Add(prev);
                        triangles.Add(next);
                    }
                    prev=next;
                }
            }

            // Split once for a smoother curved opening on coarse source faces.
            Vector3 ab=new Vector3(.5f,.5f,0), bc=new Vector3(0,.5f,.5f), ca=new Vector3(.5f,0,.5f);
            Cut(Vector3.right,ab,ca);
            Cut(ab,Vector3.up,bc);
            Cut(ca,bc,Vector3.forward);
            Cut(ab,bc,ca);
        }

        var mesh = new Mesh { name = "Lining" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(shading);
        mesh.SetUVs(0,uv);
        mesh.SetUVs(1,panel);
        mesh.SetTriangles(triangles,0);
        mesh.bindposes = bones.Select(b => b.worldToLocalMatrix).ToArray();
        mesh.boneWeights = weights.ToArray();
        renderer.sharedMesh = WardrobeBake.Save(mesh,Dir+"Lining.asset");
        renderer.bones = bones.ToArray();
        renderer.rootBone = bones[0];
        renderer.localBounds = new Bounds(new Vector3(0,.89f,0),Vector3.one);
        var fabric = new Material(Shader.Find("Silk/Lining")) { name = "Lining", renderQueue = 2450 };
        fabric.SetTexture("_LaceBorder", WardrobeBake.LaceBorder());
        renderer.sharedMaterial = WardrobeBake.Save(fabric,Dir+"Lining.mat");
    }

    public static void WriteRegions(System.IO.BinaryWriter writer, SkinnedMeshRenderer renderer)
    {
        var mesh = renderer.sharedMesh;
        var p = mesh.vertices;
        var t = mesh.triangles;
        var w = mesh.boneWeights;
        var bones = renderer.bones;
        var coords = new List<Vector4>();
        mesh.GetUVs(2, coords);
        for (int i = 0; i < t.Length; i += 3)
        {
            int a = t[i], b = t[i + 1], c = t[i + 2];
            var v = (p[a] + p[b] + p[c]) / 3;
            string bone = bones[w[a].boneIndex0].name;
            GrabRegion region;
            if (renderer.name == "Lining")
                region = GrabRegion.None;
            else if (renderer.name == "face")
                region = GrabRegion.Head;
            else if (renderer.name == "body" && (coords[a].w > 1.5f || coords[b].w > 1.5f || coords[c].w > 1.5f))
                region = v.z > .11f ? GrabRegion.FrontHem : v.z < -.067f ? GrabRegion.BackHem : GrabRegion.SideHem;
            else if (v.y < .14f)
                region = GrabRegion.Shoe;
            else if (renderer.name == "body" && v.y < .84f)
                region = GrabRegion.Leg;
            else if (bone.StartsWith("Sash"))
                region = GrabRegion.Sash;
            else if (bone.StartsWith("Ribbon"))
                region = GrabRegion.Ribbon;
            else if (bone.StartsWith("Tail") || bone.StartsWith("Tip"))
                region = GrabRegion.Tail;
            else if (bone.StartsWith("Ornament"))
                region = GrabRegion.Ornament;
            else if (bone.StartsWith("Fringe") || bone.StartsWith("SideLock") || renderer.name == "hair" && v.y > 1.29f && v.z > .11f)
                region = GrabRegion.Fringe;
            else if (v.y > 1.26f)
                region = GrabRegion.Head;
            else if (bone.StartsWith("Sleeve"))
                region = GrabRegion.Sleeve;
            else if (Mathf.Abs(v.x) > .394f)
                region = GrabRegion.Hand;
            else if (renderer.name == "hair" && Mathf.Abs(v.x) > .345f && Mathf.Abs(v.x) < .394f)
                region = GrabRegion.Sleeve;
            else if (Mathf.Abs(v.x) > .174f)
                region = GrabRegion.Arm;
            else if (Mathf.Abs(v.x) > .096f && v.y > 1.14f)
                region = GrabRegion.Shoulder;
            else
                region = GrabRegion.Bodice;
            if (region == GrabRegion.Ribbon || region == GrabRegion.Tail || region == GrabRegion.Fringe || region == GrabRegion.Sleeve)
                if (bone.EndsWith("L") || bone.EndsWith("R"))
                    v.x = (bone.EndsWith("L") ? 1 : -1) * Mathf.Max(.001f, Mathf.Abs(v.x));
            writer.Write((byte)region);
            writer.Write(v.x > 0);
        }
    }
}
