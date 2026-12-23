using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Run in batch mode with -executeMethod StockingContactSmoke.Run (without -quit).
[InitializeOnLoad]
public static class StockingContactSmoke
{
    const string Key = "StockingContactSmoke";
    const float Dt = 1f / 60;
    static int stage, startFrame;
    static double deadline;
    static Camera view;
    static string output, error;
    static int failures;
    static StockingContactSmoke()
    {
        if (SessionState.GetBool(Key, false)) Register();
    }

    public static void Run() => Start(nameof(Run));
    public static void Benchmark() => Start(nameof(Benchmark));
    public static void Relief() => Start(nameof(Relief));

    static void Start(string mode)
    {
        SessionState.SetString(Key + ".mode", mode);
        SessionState.SetBool(Key + ".opts", EditorSettings.enterPlayModeOptionsEnabled);
        EditorSettings.enterPlayModeOptionsEnabled = false;
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        SessionState.SetBool(Key, true);
        Register();
        EditorApplication.EnterPlaymode();
    }

    static void Register()
    {
        deadline = EditorApplication.timeSinceStartup + 900;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        Application.logMessageReceived -= Observe;
        Application.logMessageReceived += Observe;
    }

    static void Observe(string message, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            error = message + "\n" + trace;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static T Field<T>(object item, string name) =>
        (T)item.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(item);

    static void Tick()
    {
        try
        {
            Require(EditorApplication.timeSinceStartup < deadline, "Contact check timed out");
            Require(error == null, error);
            if (!EditorApplication.isPlaying || Time.frameCount < startFrame + 6) return;
            string mode = SessionState.GetString(Key + ".mode", "");
            if (mode == nameof(Relief))
            {
                reliefFrames ??= CheckRelief();
                if (!reliefFrames.MoveNext())
                {
                    Require(error == null, error);
                    Finish(0);
                }
                return;
            }
            if (stage == 0)
            {
                var id = Environment.GetEnvironmentVariable("KNIT_CASE") ?? "contact";
                output = Path.Combine("Logs", "knit-contact", id);
                Directory.CreateDirectory(output);
                var controller = UnityEngine.Object.FindObjectOfType<CameraController>();
                view = controller.GetComponent<Camera>();
                Check("Keqing", Field<StockingInteraction>(controller, "fabric"), null);
                if (mode == nameof(Benchmark))
                {
                    Require(error == null, error);
                    Finish(0);
                    return;
                }
                GameObject.Find("CharacterRoster").transform.Find("YaeMiko").GetComponent<Button>().onClick.Invoke();
                startFrame = Time.frameCount;
                stage++;
                return;
            }
            var actor = UnityEngine.Object.FindObjectOfType<StarRailWardrobeActor>();
            if (!actor || actor.characterId != "YaeMiko" || actor.Stockings == null) return;
            if (actor.Idle) actor.ToggleIdle();
            Check("Yae", actor.Stockings, actor);
            Require(error == null, error);
            Require(failures == 0, failures + " contact failures");
            Debug.Log("KNIT_COMPLETE both characters, failures=" + failures);
            Finish(0);
        }
        catch (Exception ex)
        {
            Debug.LogError("KNIT_FAILED " + ex);
            Finish(1);
        }
    }

    static void Finish(int code)
    {
        SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= Observe;
        EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool(Key + ".opts", true);
        EditorApplication.Exit(code);
    }

    static void Check(string name, StockingInteraction cloth, StarRailWardrobeActor actor)
    {
        var oldTarget = view.targetTexture;
        var screen = RenderTexture.GetTemporary(960, 720, 24);
        view.targetTexture = screen;
        float saved = Time.captureDeltaTime;
        Time.captureDeltaTime = Dt;
        try
        {
            var patch = Field<StockingPatch>(cloth, "patch");
            var surface = Field<StockingSurface>(cloth, "surface");
            void Step(Vector2 pointer)
            {
                if (actor) actor.Tick(Dt);
                else cloth.body.BeforeAnimation();
                cloth.Update(pointer, false);
            }
            void Select(int style)
            {
                if (actor) actor.SelectStyle(style);
                else cloth.SelectStyle(style);
            }
            bool benchmark = SessionState.GetString(Key + ".mode", "") == nameof(Benchmark);
            Select(2);
            if (benchmark)
            {
                // Editor startup times vary. Rewind instead of measuring whatever
                // idle pose happened to be visible on the sixth editor frame.
                var animator = surface.Space.GetComponentInParent<Animator>();
                animator.Play(animator.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, 0);
                animator.Update(0);
            }
            view.Render();
            Require(surface.body.renderer.isVisible, name + " is not rendered");
            // Fixed 960 x 720 viewer coordinates. Check actual ray hits on both
            // legs so an off-target grab cannot silently pass.
            var grips = actor
                ? new[] { new Vector2(512.76f, 271.80f), new Vector2(434.64f, 196.20f), new Vector2(498.36f, 234.00f), new Vector2(445.44f, 271.80f) }
                : new[] { new Vector2(500.16f, 239.40f), new Vector2(463.44f, 180.00f), new Vector2(496.56f, 207.00f), new Vector2(459.84f, 239.40f) };
            var directions = new[] {new Vector2(1, -.08f), new Vector2(-1,.18f),
                new Vector2(1, .33f), new Vector2(-1,-.31f)};
            var styles = cloth.wardrobe.styles;
            var mesh = Field<Mesh>(patch, "mesh");
            Require(styles.Length >= 17, "Missing wardrobe styles");
            if (benchmark)
            {
                Measure(cloth, patch, mesh, grips[0]);
                return;
            }
            CheckReplay(cloth, surface, patch, mesh, grips[0]);
            const int seed = 174291;
            var random = new System.Random(seed);
            for (int i = 0; i < styles.Length; ++i)
            {
                Select(i);
                float minimum = Range * 1000;
                // Keep the original regression points and add a generated direction,
                // reach and ramp duration on a different grip for each style.
                for (int j = 0; j <= grips.Length; ++j)
                {
                    string id = name + "-" + i + "-" + j;
                    bool generated = j == grips.Length;
                    int grip = generated ? i % grips.Length : j;
                    var start = grips[grip];
                    var direction = directions[grip];
                    float fraction = j == 2 ? .84f : .62f;
                    int ramp = 12;
                    if (generated)
                    {
                        direction.y = (float)random.NextDouble() * 1.4f - .7f;
                        fraction = Mathf.Lerp(.48f, .89f, (float)random.NextDouble());
                        ramp = random.Next(4, 17);
                        id += $" seed={seed} slope={direction.y:R} fraction={fraction:R} ramp={ramp}";
                    }
                    var hit = cloth.Pick(start);
                    Require(hit.cloth && !hit.hem && hit.bind.w * direction.x < 0, id + " invalid grip");
                    float size = Mathf.Lerp(.066f, StockingGrid.MaxRadius, Mathf.InverseLerp(.10f,.69f,hit.bind.y));
                    float reach = size * 1.34f * styles[i].elasticity * fraction;
                    Vector2 delta = direction.normalized * reach * view.pixelHeight /
                        (2 * view.WorldToScreenPoint(hit.world).z * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f));
                    var target = start + delta;
                    cloth.Begin(hit, start);
                    float gap = Range * 1000;
                    for (int n = 1; n <= 20; n++)
                    {
                        var pixel = Vector2.Lerp(start, target, (float)n / ramp);
                        cloth.Drag(pixel, true);
                        Step(pixel);
                        if (n == 8) gap = MinimumGap(surface, mesh, hit);
                    }
                    Require(patch.Held && cloth.Count == 0 && patch.Tension > .3f, id + " invalid pull " + patch.Tension);
                    if (!generated && Environment.GetEnvironmentVariable("KNIT_CASE") != null) Capture(id, hit.world);
                    float held = MinimumGap(surface, mesh, hit);
                    gap = Mathf.Min(gap, held);
                    cloth.Drag(target, false);
                    for (int n = 0; n < 48; ++n)
                    {
                        Step(target);
                        if (n == 4) gap = Mathf.Min(gap, MinimumGap(surface, mesh, hit));
                    }
                    minimum = Mathf.Min(gap, minimum);
                    if (gap < -.01f) failures++;
                    if (gap < -.01f) Debug.Log($"KNIT_GAP {id} held={held:F4} min={gap:F4}mm");
                    Require(!patch.Active && cloth.Count == 0, id + " failed to settle");
                    cloth.Cancel();
                }
                // A deliberate over-limit pull must still open a hole.
                var origin = grips[0];
                var picked = cloth.Pick(origin);
                cloth.Begin(picked, origin);
                var end = origin + Vector2.right * (.42f * view.pixelHeight);
                cloth.Drag(end, true);
                Step(end);
                Require(cloth.Count == 1, "Missing tear " + name + i);
                cloth.Undo();
                Require(cloth.Count == 0, "Undo failed " + name + i);
                Debug.Log($"KNIT_STYLE {name} {i} {styles[i].title} min={minimum:F4}mm");
            }
        }
        finally { Time.captureDeltaTime = saved; view.targetTexture = oldTarget; RenderTexture.ReleaseTemporary(screen); }
    }

    // Compare to full resampling at every step. Interleave stationary presses,
    // bone changes, substep-sized moves and a release. A near-limit hand must
    // not tear from secondary motion alone, even on a very short frame.
    static void CheckReplay(StockingInteraction cloth, StockingSurface surface, StockingPatch patch, Mesh mesh, Vector2 origin)
    {
        var hit = cloth.Pick(origin);
        Require(hit.cloth && !hit.hem, "Replay missed grip");
        var legs = Field<Transform[,]>(patch, "legs");
        var thigh = legs[hit.bind.w > 0 ? 1 : 0, 0];
        var pose = thigh.localRotation;
        float[] intervals = { Dt, .05f, 1f / 240, 1f / 120, 1f / 90 };
        var expected = new byte[40][];
        using var hash = SHA256.Create();
        for (int pass = 0; pass < 2; pass++)
        {
            // Both traces must go through the same Transform setter: writing
            // back an Animator quaternion can normalize it by one ULP.
            thigh.localRotation = pose;
            patch.Begin(hit);
            try
            {
                float limit = Field<float>(patch, "limit");
                for (int i = 0; i < expected.Length; i++)
                {
                    float dt = intervals[i % intervals.Length];
                    if (i == 7) thigh.localRotation = pose * Quaternion.Euler(.2f, 0, 0);
                    if (i == 10) thigh.localRotation = pose;
                    if (i == 30) patch.Release();
                    if (pass == 0 || i == 4) surface.body.BeginSample(false);
                    patch.Follow();
                    if (patch.Held)
                    {
                        float hand = i < 12 ? 0 : limit * (i % 2 == 0 ? .98f : 1.1f);
                        float relative = limit * (i % 2 == 0 ? 1.2f : .73f);
                        Require(!patch.Pull(Vector3.right * relative, hand, dt) && cloth.Count == 0,
                            "Secondary motion tore cloth at step " + i);
                    }
                    patch.Tick(dt);
                    var bounds = mesh.bounds;
                    bounds.Expand(.000002f);
                    foreach (Vector3 vertex in mesh.vertices)
                        Require(bounds.Contains(vertex), "Bounds missed a vertex");
                    using var data = Mesh.AcquireReadOnlyMeshData(mesh);
                    var digest = hash.ComputeHash(data[0].GetVertexData<byte>(0).ToArray());
                    if (pass == 0) expected[i] = digest;
                    else Require(System.Linq.Enumerable.SequenceEqual(expected[i], digest), "Cache changed geometry at step " + i);
                }
            }
            finally { thigh.localRotation = pose; patch.Stop(); }
        }
        Debug.Log("KNIT_REPLAY full and cached geometry match, steps=" + expected.Length);
    }

    // Fixed input trace, no camera rendering, readback or logging inside the timer.
    static void Measure(StockingInteraction cloth, StockingPatch patch, Mesh mesh, Vector2 origin)
    {
        const int warmup = 60, samples = 180;
        var ticks = new long[samples];
        void TimeSteps(string label, Action<int> step)
        {
            for (int i = 0; i < warmup; i++) step(i);
            var pins = new Vector3[samples];
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < samples; i++)
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                step(warmup + i);
                ticks[i] = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                pins[i] = patch.Pin;
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Require(patch.Held && cloth.Count == 0 && mesh.vertexCount > 0, label + " lost grip");
            int worst = 0;
            for (int i = 1; i < ticks.Length; ++i) if (ticks[i] > ticks[worst]) worst = i;
            Array.Sort(ticks);
            double Us(int index) => ticks[index] * 1e6 / System.Diagnostics.Stopwatch.Frequency;
            using var data = Mesh.AcquireReadOnlyMeshData(mesh);
            using var hash = SHA256.Create();
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            foreach (var p in pins) { writer.Write(p.x); writer.Write(p.y); writer.Write(p.z); }
            hash.TransformBlock(trace.GetBuffer(), 0, (int)trace.Length, null, 0);
            string digest = BitConverter.ToString(hash.ComputeHash(data[0].GetVertexData<byte>(0).ToArray())).Replace("-", "");
            Debug.Log($"KNIT_BENCH {label} n={samples} vertices={mesh.vertexCount} p50={Us(samples/2):F2}us p95={Us(samples*95/100):F2}us max={Us(samples-1):F2}us at={worst} alloc={allocated} sha256={digest}");
        }

        var hit = cloth.Pick(origin);
        Require(hit.cloth && !hit.hem, "Benchmark missed grip");
        patch.Begin(hit);
        TimeSteps("patch-press", i =>
        {
            patch.Follow();
            patch.Pull(Vector3.zero, 0, Dt);
            patch.Tick(Dt);
        });
        TimeSteps("patch-drag", i =>
        {
            patch.Follow();
            var delta = new Vector3(.048f, .024f * Mathf.Sin(i * .08f), 0);
            patch.Pull(delta, delta.magnitude, Dt);
            patch.Tick(Dt);
        });
        TimeSteps("follow", i => patch.Follow());
        patch.Stop();
        cloth.Begin(hit, origin);
        void Frame(Vector2 pixel)
        {
            cloth.Drag(pixel, true);
            cloth.body.BeforeAnimation();
            cloth.Update(pixel, false);
        }
        TimeSteps("interaction-press", i => Frame(origin));
        TimeSteps("interaction-drag", i => Frame(origin + new Vector2(17, 8 * Mathf.Sin(i * .08f))));
        cloth.Cancel();
    }

    static IEnumerator<int> reliefFrames;

    // -executeMethod StockingContactSmoke.Relief. Lock the pose and camera:
    // only the shading should change across runs, not the tear or yarn geometry.
    static IEnumerator<int> CheckRelief()
    {
        output = Path.Combine("Logs", "knit-contact", Environment.GetEnvironmentVariable("KNIT_CASE") ?? "relief");
        Directory.CreateDirectory(output);
        var controller = UnityEngine.Object.FindObjectOfType<CameraController>();
        view = controller.GetComponent<Camera>();
        var cloth = Field<StockingInteraction>(controller, "fabric");
        foreach (var frame in ReliefViews(controller, cloth, null)) yield return frame;
        GameObject.Find("CharacterRoster").transform.Find("YaeMiko").GetComponent<Button>().onClick.Invoke();
        StarRailWardrobeActor actor;
        do
        {
            yield return 0;
            actor = UnityEngine.Object.FindObjectOfType<StarRailWardrobeActor>();
        } while (!actor || actor.characterId != "YaeMiko" || actor.Stockings == null);
        foreach (var frame in ReliefViews(controller, actor.Stockings, actor)) yield return frame;
    }

    static IEnumerable<int> ReliefViews(CameraController controller, StockingInteraction cloth, StarRailWardrobeActor actor)
    {
        string prefix = actor ? "yae-" : "";
        var cameraPose = new Pose(view.transform.position, view.transform.rotation);
        controller.enabled = false;
        int style = int.Parse(Environment.GetEnvironmentVariable("KNIT_STYLE") ?? "4");
        Require(style >= 0 && style < cloth.wardrobe.styles.Length, "Invalid KNIT_STYLE");
        float fov = view.fieldOfView;
        if (actor)
        {
            if (actor.Idle) actor.ToggleIdle();
            actor.SelectStyle(style);
        }
        else
        {
            cloth.SelectStyle(style);
            var animator = Field<StockingSurface>(cloth, "surface").Space.GetComponentInParent<Animator>();
            animator.Play(animator.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, 0);
            animator.Update(0);
            animator.speed = 0;
        }
        view.enabled = false;
        var screen = RenderTexture.GetTemporary(960, 720, 24);
        var sampler = UnityEngine.Profiling.CustomSampler.Create("Knit relief view", true);
        var recorder = sampler.GetRecorder();
        var surface = Field<StockingSurface>(cloth, "surface");
        var skin = surface.body.renderer;
        var materials = skin.sharedMaterials;
        var original = materials[surface.materialIndex];
        var patch = Field<StockingPatch>(cloth, "patch");
        var baseline = Environment.GetEnvironmentVariable("KNIT_REFERENCE");
        Shader referenceShader = null;
        Material reference = null;
        try
        {
            if (!string.IsNullOrEmpty(baseline))
            {
                referenceShader = ShaderUtil.CreateShaderAsset(File.ReadAllText(baseline)
                    .Replace("Shader \"Silk/ToonBody\"", "Shader \"Hidden/KnitReference\""));
                Require(referenceShader && referenceShader.isSupported && !ShaderUtil.ShaderHasError(referenceShader), "Invalid reference shader");
                reference = new Material(original) { shader = referenceShader };
            }
            void Use(Material material)
            {
                materials[surface.materialIndex] = material;
                skin.sharedMaterials = materials;
                patch.Sync();
            }
            void Pair(string id, Vector3 target, float halfHeight)
            {
                if (reference)
                {
                    Use(reference);
                    Capture(prefix + id + "-before", target, halfHeight, 576, 768);
                    Use(original);
                }
                Capture(prefix + id, target, halfHeight, 576, 768);
            }
            view.targetTexture = screen;
            view.Render();
            var a = cloth.Pick(actor ? new Vector2(512.76f, 271.8f) : new Vector2(500.16f, 239.4f));
            var b = cloth.Pick(actor ? new Vector2(498.36f, 234f) : new Vector2(496.56f, 207f));
            Require(a.cloth && b.cloth && a.bind.w * b.bind.w > 0, "Relief probe missed grip");
            var focus = (a.world + b.world) * .5f;
            float extent = .058f + Vector3.Distance(a.world, b.world) * .5f;
            Pair("intact", focus, extent);
            FabricProperties.LoadReliefPair(Field<StockingDamage>(cloth, "damage"), a.bind, b.bind);
            patch.Sync();
            cloth.Update(Vector2.zero, false);
            Require(cloth.Count == 2, "Relief pair did not load");
            view.Render();
            Pair("far", focus, .78f);
            Pair("front", focus, extent);
            view.fieldOfView = 13;
            Pair("macro", a.world, .054f);
            view.fieldOfView = fov;
            view.transform.Rotate(Vector3.up, -32, Space.World);
            Pair("oblique", focus, extent);
            view.fieldOfView = 13;
            Pair("detail", a.world, .054f);
            // The yarn is GPU-skinned, but the camera culls the CPU bounds.
            // Check both centres independently of how the body was imported.
            var openings = surface.Space.Find("Torn yarn").GetComponentsInChildren<MeshRenderer>();
            Require(openings.Length == 2, "Expected two yarn meshes");
            foreach (var hit in new[] { a, b })
                Require(Array.Exists(openings, r => r.enabled && r.bounds.Contains(hit.world)),
                    $"Yarn bounds miss {hit.world:F4}, first box: {openings[0].bounds}");
            // Time the close-up that actually samples the extra weave, not the overview.
            view.transform.position = a.world - view.transform.forward * (.054f / Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f));
            var gpu = new[] { new List<double>(), new List<double>() };
            var frame = new[] { new List<double>(), new List<double>() };
            recorder.enabled = true;
            // Alternate short blocks, excluding the first 15 frames after each
            // switch so delayed GPU timestamps cannot leak into the other arm.
            for (int block = 0; block < (reference ? 4 : 2); block++)
            {
                int arm = reference && (block == 0 || block == 3) ? 1 : 0;
                Use(arm == 1 ? reference : original);
                for (int i = 0; i < 60; i++)
                {
                    int tick = Time.frameCount;
                    sampler.Begin();
                    view.Render();
                    sampler.End();
                    do { yield return 0; } while (Time.frameCount == tick);
                    if (i < 15) continue;
                    frame[arm].Add(Time.unscaledDeltaTime * 1000.0);
                    if (recorder.gpuElapsedNanoseconds > 0) gpu[arm].Add(recorder.gpuElapsedNanoseconds * 1e-6);
                }
            }
            string Stats(List<double> times)
            {
                if (times.Count == 0) return "unavailable";
                times.Sort();
                return $"n={times.Count} p50={times[times.Count/2]:F4} p95={times[times.Count*95/100]:F4} max={times[times.Count-1]:F4}";
            }
            if (reference) Debug.Log($"KNIT_RELIEF {prefix}before frameMs={Stats(frame[1])} gpuMs={Stats(gpu[1])}");
            Debug.Log($"KNIT_RELIEF {prefix}{a.bind:F5} {b.bind:F5} frameMs={Stats(frame[0])} gpuMs={Stats(gpu[0])}");
            Use(original);
            cloth.Repair();
            Require(cloth.Count == 0, "Relief pair failed to clear");
        }
        finally
        {
            recorder.enabled = false;
            materials[surface.materialIndex] = original;
            skin.sharedMaterials = materials;
            if (reference) UnityEngine.Object.Destroy(reference);
            if (referenceShader) UnityEngine.Object.Destroy(referenceShader);
            view.targetTexture = null;
            view.fieldOfView = fov;
            view.transform.SetPositionAndRotation(cameraPose.position, cameraPose.rotation);
            view.enabled = controller.enabled = true;
            RenderTexture.ReleaseTemporary(screen);
        }
    }

    static void Capture(string id, Vector3 target, float extent = .129f, int width = 512, int height = 448)
    {
        var home = view.transform.position;
        var previous = view.targetTexture;
        var active = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            view.transform.position = target - view.transform.forward *
                (extent / Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f));
            view.targetTexture = rt;
            view.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(output, id + ".png"), tex.EncodeToPNG());
        }
        finally
        {
            view.transform.position = home;
            view.targetTexture = previous;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.Destroy(tex);
        }
    }

    // Independent narrow phase against the animated triangles. Ignore the yarn
    // texture entirely: mesh openings and translucent silk are not penetrations.
    const float Cell = .009f;
    const float Range = .003f;
    struct Face
    {
        public Vector3 origin, normal, u, v;
        public float Gap(Vector3 p)
        {
            var d = p - origin;
            float height = Vector3.Dot(d, normal);
            if (Mathf.Abs(height) >= Range) return Range;
            float x = Vector3.Dot(d, u), y = Vector3.Dot(d, v);
            return x >= -.0001f && y >= -.0001f && x + y <= 1.0001f ? height : Range;
        }
    }

    static Vector3Int CellAt(Vector3 p) => Vector3Int.FloorToInt(p / Cell);
    static float MinimumGap(StockingSurface s, Mesh mesh, StockingSurface.Hit hit)
    {
        var bins = new Dictionary<Vector3Int, List<int>>();
        var faces = new List<Face>();
        var skin = s.body;
        skin.BeginSample();
        // The probe's 17 cm search exceeds the runtime grab radius. Do not
        // reuse its band index: it could hide exactly the omission being tested.
        for (int tile = 0; tile < s.grid.TileCount; tile++)
        {
            var t = s.grid.GetTile(tile);
            if (t.bounds.SqrDistance(hit.bind) > .17f * .17f) continue;
            int i = t.triangle, a = skin.triangles[i], b = skin.triangles[i+1], c = skin.triangles[i+2];
            if (s.bind[a].w * hit.bind.w <= 0) continue;
            skin.SampleTriangle(i);
            Vector3 p = skin.positions[a], q = skin.positions[b], r = skin.positions[c];
            Vector3 ab = q-p, ac = r-p, cross = Vector3.Cross(ab, ac);
            float det = cross.sqrMagnitude;
            if (det < 1e-19f) continue;
            Vector3 normal = cross / Mathf.Sqrt(det);
            if (Vector3.Dot(normal, skin.normals[a] + skin.normals[b] + skin.normals[c]) < 0) normal = -normal;
            int id = faces.Count;
            faces.Add(new Face { origin = p, normal = normal, u = Vector3.Cross(ac, cross) / det, v = Vector3.Cross(cross, ab) / det });
            var low = CellAt(Vector3.Min(p, Vector3.Min(q, r)) - Range * Vector3.one);
            var high = CellAt(Vector3.Max(p, Vector3.Max(q, r)) + Range * Vector3.one);
            for (int x = low.x; x <= high.x; x++)
                for (int y = low.y; y <= high.y; y++)
                    for (int z = low.z; z <= high.z; z++)
                    {
                        var key = new Vector3Int(x, y, z);
                        if (!bins.TryGetValue(key, out var list)) bins[key] = list = new List<int>();
                        list.Add(id);
                    }
        }
        int tested = 0;
        float minimum = Range;
        void Sample(Vector3 p)
        {
            if (!bins.TryGetValue(CellAt(p), out var candidates)) return;
            float nearest = Range;
            foreach (int id in candidates)
            {
                float d = faces[id].Gap(p);
                if (Mathf.Abs(d) < Mathf.Abs(nearest)) nearest = d;
            }
            if (nearest == Range) return;
            tested++;
            minimum = Mathf.Min(minimum, nearest);
        }
        var vertices = mesh.vertices;
        var tris = mesh.triangles;
        var used = new bool[vertices.Length];
        for (int i = 0; i < tris.Length; i += 3)
        {
            Vector3 a = vertices[tris[i]], b = vertices[tris[i+1]], c = vertices[tris[i+2]];
            Sample((a + b + c) / 3);
            for (int j = 0; j < 3; j++)
            {
                int x = tris[i+j], y = tris[i+(j+1)%3];
                if (!used[x]) { Sample(vertices[x]); used[x] = true; }
                if (x < y) Sample((vertices[x] + vertices[y]) * .5f);
            }
        }
        Require(tested > 10, "Contact probe did not hit the leg");
        return minimum * 1000;
    }
}
