using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Makes a posed MMD actor feel alive: breathing weight shift, blinking,
// gaze that follows the pointer, facial expressions and short reactions to
// touch (chest press, head pat). Runs after ActorPoses, which rewrites the
// base pose every frame, so the offsets here never accumulate.
[DefaultExecutionOrder(-10)]
public sealed class ActorLife : MonoBehaviour
{
    // Localisation keys for the expression menu, in order.
    public static readonly string[] ExpressionKeys = { "平静", "微笑", "坏笑", "害羞", "惊讶", "生气", "眨眼" };

    public enum Reaction { Press, Pat, Poke }
    float cheekLeft;

    public bool followPointer = true;
    // Scripted pointer for captures (null: the real mouse).
    public static Vector2? PointerOverride;
    public int Expression { get; private set; }

    SkinnedMeshRenderer face;
    readonly Dictionary<string, int> morph = new Dictionary<string, int>();
    readonly Dictionary<int, float> weight = new Dictionary<int, float>();
    readonly Dictionary<int, float> goal = new Dictionary<int, float>();
    Transform spine, neck, head, eyeL, eyeR, upperL, upperR, thighL, thighR;
    Quaternion eyeRestL, eyeRestR;
    Vector3 eyeForwardL, eyeForwardR;
    Quaternion gaze = Quaternion.identity;
    Vector3 eyeTarget;
    ActorPoses poses;
    float time, blinkAt = 2, blinkPhase = -1;
    Reaction reaction;
    float reactionLeft, flinch, flinchSpeed, tilt, tiltSpeed;
    bool patting;

    HeadGuard guard;

    void Awake()
    {
        poses = GetComponent<ActorPoses>();
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.sharedMesh && r.sharedMesh.blendShapeCount > 0 && (face == null || r.name == "Face")) face = r;
        if (face)
            for (int i = 0; i < face.sharedMesh.blendShapeCount; i++) morph[face.sharedMesh.GetBlendShapeName(i)] = i;
            // Genshin's kits have no such mouths; these are the nearest they do have.
            foreach (var (name, near) in new[] { ("笑う１", "ワ"), ("う２", "お"), ("口角上げ右", "にやり") })
                if (!morph.ContainsKey(name) && morph.TryGetValue(near, out int at)) morph[name] = at;
        var map = new Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true)) map[t.name] = t;
        Transform Get(string n) => map.TryGetValue(n, out var t) ? t : null;
        spine = Get("Bip001 Spine1") ?? Get("Bip001 Spine");
        neck = Get("Bip001 Neck");
        head = Get("Bip001 Head");
        eyeL = Get("Bip001 L Eye");
        eyeR = Get("Bip001 R Eye");
        upperL = Get("Bip001 L UpperArm");
        upperR = Get("Bip001 R UpperArm");
        handR = Get("Bip001 R Hand");
        thighL = Get("Bip001 L Thigh");
        thighR = Get("Bip001 R Thigh");
        if (eyeL) { eyeRestL = eyeL.localRotation; eyeForwardL = eyeL.InverseTransformDirection(Forward); }
        if (eyeR) { eyeRestR = eyeR.localRotation; eyeForwardR = eyeR.InverseTransformDirection(Forward); }
        blinkAt = Random.Range(1.5f, 3.5f);
        if (head && poses && Forward.sqrMagnitude > .001f) guard = new HeadGuard(transform, head, poses, Forward);
    }

    // Body facing from the hip joints (the prefab root may face backwards).
    Vector3 Right => thighL && thighR ? Vector3.ProjectOnPlane(thighR.position - thighL.position, Vector3.up).normalized : transform.right;
    Vector3 Forward => Vector3.Cross(Right, Vector3.up);

    public void SetExpression(int index)
    {
        Expression = Mathf.Clamp(index, 0, ExpressionKeys.Length - 1);
    }

    public void React(Reaction kind)
    {
        var springs = GetComponent<SpringBones>();
        if (springs) springs.FlickEars(kind == Reaction.Pat ? .5f : kind == Reaction.Poke ? .9f : .7f);
        reaction = kind;
        reactionLeft = kind == Reaction.Poke ? .7f : kind == Reaction.Pat ? 2.2f : 2.6f;
        if (kind != Reaction.Pat) flinchSpeed = Mathf.Max(-85f, flinchSpeed - (kind == Reaction.Poke ? 40f : 70f));
    }

    // Head pat: the pointer must land on the head.
    public bool TryPat(Camera cam, Vector2 pixel)
    {
        if (!head) return false;
        var ray = cam.ScreenPointToRay(pixel);
        float scale = Mathf.Abs(transform.lossyScale.y);
        Vector3 center = head.position + Vector3.up * .09f * scale;
        Vector3 toCenter = center - ray.origin;
        float along = Vector3.Dot(toCenter, ray.direction);
        if (along <= 0 || (toCenter - ray.direction * along).magnitude > .13f * scale) return false;
        // The lower front of the head is the face: a cheek poke, not a pat.
        Vector3 near = ray.origin + ray.direction * along;
        if (near.y < head.position.y + .06f * scale && Vector3.Dot(near - head.position, Forward) > 0)
        {
            patting = false;
            React(Reaction.Poke);
            cheekLeft = 2f;
            return true;
        }
        patting = true;
        React(Reaction.Pat);
        return true;
    }

    float patTravel;

    public void Pat(Vector2 delta)
    {
        if (!patting) return;
        tiltSpeed = Mathf.Clamp(tiltSpeed + Mathf.Clamp(delta.x, -40, 40) * .9f, -64f, 64f);
        reactionLeft = Mathf.Max(reactionLeft, 1.4f);
        // Every stroke of the hand: a heart, a wag, the ears give a little.
        patTravel += delta.magnitude;
        if (patTravel > 150)
        {
            patTravel = 0;
            float scale = Mathf.Abs(transform.lossyScale.y);
            if (head) Affection.Hearts(head.position + Vector3.up * .3f * scale, 1);
            var springs = GetComponent<SpringBones>();
            if (springs) { springs.Wag(1.8f); springs.FlickEars(.3f); }
        }
    }

    // Praise him: a happy face, ears and tail, a little bounce, hearts and a line.
    public void Praise()
    {
        React(Reaction.Pat);
        reactionLeft = 3.2f;
        float scale = Mathf.Abs(transform.lossyScale.y);
        var springs = GetComponent<SpringBones>();
        if (springs) { springs.FlickEars(1.1f); springs.Wag(3f); }
        var chest = GetComponent<ChestTouch>();
        if (chest) chest.Bounce(Vector3.up * .3f * scale);
        if (head)
        {
            Affection.Hearts(head.position + Vector3.up * .34f * scale, 5);
            Affection.Say(head.position + Vector3.up * .05f * scale);
        }
    }

    public void EndPat() => patting = false;

    // ---- little games -------------------------------------------------
    // Flexing and "boo!" were dropped: the user found them unsettling.
    public enum Game { Tickle, Wave, HighFive, Wag }
    public static readonly string[] GameKeys = { "挠痒", "挥手", "击掌", "摇尾巴" };
    Game game;
    float gameLeft, gameTime, armWeight, armSpeed, clapped, laugh, warmth, lean, nod;
    Transform handR;

    static readonly string[][] GameLines =
    {
        new[] { "Ha-ha! Stop, that tickles!", "Ха-ха! Хватит, щекотно!" },
        new[] { "Hey there!", "Привет!" },
        new[] { "High five! Tap my hand.", "Дай пять! Коснись ладони." },
        new[] { "It moves on its own...", "Он сам так делает..." },
    };

    void Tell(string en, string ru)
    {
        if (head) Affection.Say(head.position + Vector3.up * .05f * Mathf.Abs(transform.lossyScale.y), en, ru);
    }

    public void Play(Game what)
    {
        if (what == Game.Tickle && game == Game.Tickle && gameLeft > .6f) { gameLeft = 1.8f; return; }
        game = what;
        gameTime = 0;
        clapped = 0;
        gameLeft = what == Game.HighFive ? 5f : what == Game.Tickle ? 2f : what == Game.Wag ? 3.6f : 2.6f;
        Tell(GameLines[(int)what][0], GameLines[(int)what][1]);
        var springs = GetComponent<SpringBones>();
        if (!springs) return;
        if (what == Game.Wag) { springs.Wag(3.6f); springs.FlickEars(.35f); }
        else if (what == Game.Tickle) springs.FlickEars(.5f);
    }

    // A layer of clothing came off or went back on.
    public void Dressing(string en, string ru, bool shy)
    {
        Tell(en, ru);
        if (shy) cheekLeft = 1.5f;
        GetComponent<SpringBones>()?.FlickEars(.8f);
        GetComponent<ChestTouch>()?.Bounce(Vector3.up * .2f * Mathf.Abs(transform.lossyScale.y));
    }

    // High five: the raised palm has to be tapped.
    public bool TryClap(Camera cam, Vector2 pixel)
    {
        if (game != Game.HighFive || gameLeft <= 0 || clapped > 0 || armWeight < .6f || !handR) return false;
        float scale = Mathf.Abs(transform.lossyScale.y);
        Vector3 palm = handR.position + Vector3.up * .08f * scale, at = cam.WorldToScreenPoint(palm);
        float reach = Vector3.Distance(at, cam.WorldToScreenPoint(palm + cam.transform.right * .15f * scale));
        if (at.z <= 0 || ((Vector2)at - pixel).magnitude > reach) return false;
        clapped = .0001f;
        gameLeft = 1.1f;
        Affection.Hearts(palm, 5);
        Tell("Nice one!", "Отлично!");
        GetComponent<SpringBones>()?.Wag(2.5f);
        GetComponent<ChestTouch>()?.Bounce(Vector3.up * .3f * scale);
        return true;
    }

    // Everything here is small and uneven on purpose: he shifts, leans and
    // settles, with the arm arriving on a spring, never a clockwork swing.
    void PlayGame(float dt, Vector3 right, Vector3 forward)
    {
        gameLeft -= dt;
        gameTime += dt;
        bool playing = gameLeft > 0;
        bool arm = playing && (game == Game.Wave || game == Game.HighFive);
        // Critically damped: starts soft, slows down before it stops.
        float speed = arm ? 7.5f : 5.5f;
        armSpeed += ((arm ? 1 : 0) - armWeight) * speed * speed * dt - armSpeed * 2 * speed * dt;
        armWeight = Mathf.Clamp01(armWeight + armSpeed * dt);
        laugh = Mathf.Lerp(laugh, playing && game == Game.Tickle ? 1 : 0, 1 - Mathf.Exp(-dt * 5));
        warmth = Mathf.Lerp(warmth, playing ? 1 : 0, 1 - Mathf.Exp(-dt * 3.5f));

        // Head and torso take part in every game.
        float noise = Mathf.PerlinNoise(time * 1.7f, 3.1f) - .5f;
        lean = warmth * (game == Game.Wave ? 3.5f : game == Game.HighFive ? -2f : game == Game.Wag ? 4.5f : 7 * noise);
        nod = laugh * (5 + 3 * Mathf.Sin(gameTime * 9.5f) * Mathf.PerlinNoise(time * 2.3f, .7f));
        if (spine && laugh > .001f)
        {
            // Laughing: folds a little, twists away from the hand, the chest hops.
            float hop = Mathf.Sin(gameTime * 19) * .55f * Mathf.PerlinNoise(time * 2, 9);
            spine.rotation = Quaternion.AngleAxis(laugh * (3.2f + hop), right) *
                             Quaternion.AngleAxis(laugh * 9 * (Mathf.PerlinNoise(time * 1.3f, 5.5f) - .5f), Vector3.up) *
                             Quaternion.AngleAxis(laugh * 5 * (Mathf.PerlinNoise(1.2f, time * 1.5f) - .5f), forward) * spine.rotation;
        }
        if (armWeight < .002f || !upperR || !poses) return;
        float m = Mathf.Abs(transform.lossyScale.y);
        Vector3 up = Vector3.up, shoulder = upperR.position;
        if (game == Game.HighFive)
        {
            clapped += clapped > 0 ? dt : 0;
            // The palm gives back on the clap and returns.
            float push = clapped > 0 ? Mathf.Sin(Mathf.Clamp01(clapped / .4f) * Mathf.PI) : 0;
            float sway = Mathf.Sin(time * 1.9f) * .006f;
            poses.Gesture(true, shoulder + (right * (-.01f + sway) + up * (.06f + sway) + forward * (.38f - .1f * push)) * m,
                right * .55f - up + forward * .1f, up + forward * (.12f - .55f * push) + right * .08f, forward, 5, armWeight);
        }
        else
        {
            // An easy wave from the elbow: three swings that die out, the hand a beat late.
            float fade = Mathf.Clamp01(gameLeft / 1.1f), beat = gameTime * 8.2f - 1.2f;
            float swing = Mathf.Sin(beat) * fade, late = Mathf.Sin(beat - .7f) * fade;
            poses.Gesture(true, shoulder + (right * (.03f + .04f * swing) + up * .05f + forward * .3f) * m,
                right * .5f - up + forward * -.1f, up + right * (.12f + .3f * late) + forward * .1f, forward + right * -.1f, 9, armWeight);
        }
    }

    void GameFace()
    {
        if (gameLeft <= 0) return;
        switch (game)
        {
            // A real grin with squeezed eyes that open for a moment between laughs.
            case Game.Tickle:
                Set("笑う１", .8f); Set("口角上げ", .5f); Set("困る", .45f); Set("上", .4f);
                Set("笑い", Mathf.PerlinNoise(time * 1.1f, 7) > .36f ? 1 : .15f);
                break;
            case Game.Wave: Set("口角上げ", 1); Set("上", .45f); Set("にこり", .35f); break;
            case Game.HighFive:
                Set("口角上げ", 1); Set("上", .4f);
                if (clapped > 0) { Set("笑う１", .75f); Set("笑い", 1); }
                break;
            case Game.Wag: Set("口角上げ", .6f); Set("困る", .3f); Set("にこり", .3f); break;
        }
    }

    void Set(string name, float value)
    {
        if (morph.TryGetValue(name, out int i)) goal[i] = Mathf.Max(goal.TryGetValue(i, out var g) ? g : 0, value);
    }

    void Express(int index)
    {
        switch (index)
        {
            case 1: Set("口角上げ", .75f); Set("にこり", .6f); Set("笑い", .25f); break;                 // smile
            case 2: Set("口角上げ右", 1); Set("じと目", .35f); Set("上右", .45f); break;                   // smirk
            case 3: Set("困る", .85f); Set("笑い", .3f); Set("口角上げ", .3f); Set("下", .3f); break;      // shy
            case 4: Set("びっくり", .3f); Set("上", .9f); Set("う２", .4f); break;                        // surprised
            case 5: Set("怒り", 1); Set("怒り目", .6f); Set("口角下げ", .55f); break;                     // angry
            case 6: Set("ウィンク", 1); Set("口角上げ", .8f); Set("にこり", .5f); break;                   // wink
        }
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, .05f);
        time += dt;
        Face(dt);
        Body(dt);
    }

    readonly List<int> goalKeys = new List<int>();   // reused: no garbage every frame
    void Face(float dt)
    {
        if (!face) return;
        goalKeys.Clear();
        foreach (var k in goal.Keys) goalKeys.Add(k);
        foreach (var k in goalKeys) goal[k] = 0;

        if (reactionLeft > 0)
        {
            reactionLeft -= dt;
            switch (reaction)
            {
                case Reaction.Press: Set("困る", .7f); Set("上", .5f); Set("う", .4f); break;
                case Reaction.Pat: Set("笑い", 1); Set("にこり", .8f); Set("口角上げ", .7f); break;
                case Reaction.Poke: Set("びっくり", .2f); Set("上", .8f); Set("う", .5f); break;
            }
        }
        GameFace();
        if (cheekLeft > 0)
        {
            // After a cheek poke: an embarrassed little smile.
            cheekLeft -= dt;
            float blush = .65f * Mathf.SmoothStep(0f, 1f, cheekLeft / .8f);
            Set("照れ", blush);
            Set("赤面", blush);
            Set("Blush", blush);
            Set("blush", blush);
            if (cheekLeft > 1.55f) Set("じと目", .38f);
            if (cheekLeft < 1.5f) { Set("困る", .7f); Set("笑い", .45f); Set("口角上げ", .4f); }
        }
        else Express(Expression);

        // Blink unless the eyes are already closed by the expression.
        blinkAt -= dt;
        if (blinkAt <= 0 && blinkPhase < 0) blinkPhase = 0;
        float blink = 0;
        if (blinkPhase >= 0)
        {
            blinkPhase += dt;
            blink = blinkPhase < .07f ? blinkPhase / .07f : blinkPhase < .11f ? 1 : 1 - (blinkPhase - .11f) / .1f;
            if (blinkPhase > .21f) { blinkPhase = -1; blinkAt = Random.value < .15f ? .25f : Random.Range(2.2f, 5.5f); blink = 0; }
        }
        Set("まばたき", Mathf.Clamp01(blink));

        bool hasBlink = morph.TryGetValue("まばたき", out int b);
        foreach (var kv in goal)
        {
            weight.TryGetValue(kv.Key, out float w);
            bool isBlink = hasBlink && b == kv.Key;
            w = isBlink ? kv.Value : Mathf.Lerp(w, kv.Value, 1 - Mathf.Exp(-dt * 9));   // eases in and out
            weight[kv.Key] = w;
            face.SetBlendShapeWeight(kv.Key, w * 100);
        }
    }

    // Exact underdamped spring for the two head reactions.
    // Constants below satisfy stiffness > damping^2 / 4.
    static void Relax(ref float angle, ref float speed, float stiffness, float damping, float dt)
    {
        float decay = damping * .5f;
        float frequency = Mathf.Sqrt(stiffness - decay * decay);
        float c = Mathf.Cos(frequency * dt);
        float s = Mathf.Sin(frequency * dt) / frequency;
        float gain = Mathf.Exp(-decay * dt);
        float start = angle;
        angle = gain * (start * c + (speed + decay * start) * s);
        speed = gain * (speed * c - (stiffness * start + decay * speed) * s);
    }

    void Body(float dt)
    {
        // ActorPoses rewrites these bones every frame; without it offsets would pile up.
        if (!poses || !poses.Available) return;
        bool posed = poses.Current != 0;
        Vector3 right = Right, forward = Forward;

        // Weight shift and breathing, slow and small.
        float shift = Mathf.Sin(time * 2 * Mathf.PI / 6.5f);
        float breath = Mathf.Sin(time * 2 * Mathf.PI / 4.2f);
        if (spine)
            spine.rotation = Quaternion.AngleAxis(1.4f * shift, forward) * Quaternion.AngleAxis(1.1f * Mathf.Sin(time * .61f), Vector3.up) * spine.rotation;
        if (posed)
        {
            if (upperL) upperL.rotation = Quaternion.AngleAxis(-.9f * breath, forward) * upperL.rotation;
            if (upperR) upperR.rotation = Quaternion.AngleAxis(.9f * breath, forward) * upperR.rotation;
        }

        PlayGame(dt, right, forward);
        poses.HoldKnees(1, 1 - armWeight);

        // Flinch (pitch back) and pat tilt springs.
        Relax(ref flinch, ref flinchSpeed, 90f, 11f, dt);
        Relax(ref tilt, ref tiltSpeed, 60f, 7f, dt);

        // Gaze toward the pointer (or the camera), split between neck and eyes.
        var cam = Camera.main;
        if (!neck || !cam) return;
        Vector3 target = cam.transform.position;
        // In a game he looks at you, not at the button that started it; a phone
        // has no pointer to follow, only the spot of the last touch.
        if (followPointer && warmth < .3f && (!MobileQuality.On || PointerOverride.HasValue) && (PointerOverride.HasValue || Mouse.current != null))
        {
            var ray = cam.ScreenPointToRay(PointerOverride ?? Mouse.current.position.ReadValue());
            target = ray.GetPoint(Vector3.Distance(ray.origin, neck.position) * .6f);
        }
        Vector3 look = target - neck.position;
        float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(forward, Vector3.up), Vector3.ProjectOnPlane(look, Vector3.up), Vector3.up);
        float pitch = -Mathf.Asin(Mathf.Clamp(look.normalized.y, -1, 1)) * Mathf.Rad2Deg;
        bool behind = Mathf.Abs(yaw) > 100;
        yaw = behind ? 0 : Mathf.Clamp(yaw, -32, 32);
        pitch = behind ? 0 : Mathf.Clamp(pitch + 4, -18, 14);
        var want = Quaternion.AngleAxis(yaw * .6f, Vector3.up) * Quaternion.AngleAxis(pitch * .5f + flinch + nod + (Mathf.PerlinNoise(time * .35f, 1) - .5f) * 2.4f, right) *
                   Quaternion.AngleAxis(tilt + lean + (Mathf.PerlinNoise(2, time * .3f) - .5f) * 2.6f, forward);
        gaze = Quaternion.Slerp(gaze, want, 1 - Mathf.Exp(-dt * 4.5f));
        neck.rotation = gaze * neck.rotation;
        if (dt > 0 && guard != null && (armWeight > .002f || guard.Busy)) guard.Apply(dt);

        if (eyeL && eyeR)
        {
            eyeTarget = Vector3.Lerp(eyeTarget == Vector3.zero ? target : eyeTarget, target, 1 - Mathf.Exp(-dt * 8));
            AimEyes(behind);
        }
    }

    // Both eyes turn together by one small yaw/pitch, as anime eyes do: no
    // crossing on near targets, and the iris never rolls up under the lid.
    void AimEyes(bool behind)
    {
        eyeL.localRotation = eyeRestL;
        eyeR.localRotation = eyeRestR;
        if (behind) return;
        Vector3 f = (eyeL.TransformDirection(eyeForwardL) + eyeR.TransformDirection(eyeForwardR)).normalized;
        Vector3 right = (eyeR.position - eyeL.position).normalized;
        if (Vector3.Dot(right, Right) < 0) right = -right;
        right = Vector3.ProjectOnPlane(right, f).normalized;
        Vector3 up = Vector3.Cross(f, right);
        if (Vector3.Dot(up, Vector3.up) < 0) up = -up;
        Vector3 dir = (eyeTarget - (eyeL.position + eyeR.position) * .5f).normalized;
        // Manato's eye bones pivot far behind the eyeball, so a few degrees
        // already slide the iris across the eye: keep it to a glance, and
        // never upward (the iris hides under the lid). The neck does the rest.
        float yaw = Mathf.Clamp(Vector3.SignedAngle(f, Vector3.ProjectOnPlane(dir, up), up) * .3f, -3f, 3f);
        float lift = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(Vector3.Dot(dir, up), -1, 1)) * Mathf.Rad2Deg * .2f, -1.2f, 0f);
        var turn = Quaternion.AngleAxis(yaw, up) * Quaternion.AngleAxis(-lift, Vector3.Cross(up, f));
        eyeL.rotation = turn * eyeL.rotation;
        eyeR.rotation = turn * eyeR.rotation;
    }
}
