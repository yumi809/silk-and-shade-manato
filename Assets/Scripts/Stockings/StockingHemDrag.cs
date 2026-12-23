using UnityEngine;

// Keep ownership of the cuff from pointer-down until release. Passing over
// the other leg, a hole, or bare skin during the drag cannot start a tear.
internal sealed class StockingHemDrag
{
    readonly Camera camera;
    readonly StockingPatch patch;
    readonly Wardrobe wardrobe;
    readonly TornYarn yarn;
    Vector2 origin, screenUp;
    Vector3 radial;
    float knee, upperScale, lowerScale, minimumScale, gripHeight, gripMaterial, rollDepth;
    float contactTarget, projectionOffset, rawTop, previousTarget;
    float band, velocity, slipDirection, slipSpeed, previousDt = 1f / 60f;
    float releaseTime, releasedBand, releasedOffset, releasedTension, releaseTravel;
    bool settling;

    public float GripU { get; private set; }
    public float LocalOffset { get; private set; }
    public float Tension { get; private set; }
    public float SlipSpeed => Held ? slipSpeed : 0;
    public bool Held { get; private set; }
    bool sliding, rolledGrip;
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void SilkTrackHemRelease(int active);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int SilkReadHemRelease(out float x, out float y);
#endif

    void SetHeld(bool value)
    {
        if (Held == value) return;
        Held = value;
#if UNITY_WEBGL && !UNITY_EDITOR
        SilkTrackHemRelease(value ? 1 : 0);
#endif
    }

    public Vector2 ReleasePixel(Vector2 lastHeld)
    {
        // The input system may have coalesced a release and a later cursor move.
#if UNITY_WEBGL && !UNITY_EDITOR
        if (SilkReadHemRelease(out float x, out float y) != 0)
            return new Vector2(x * Screen.width, y * Screen.height);
#endif
        return lastHeld;
    }

    public StockingSurface.Hit Grip { get; private set; }
    public Vector4 Bind => Grip.bind;

    public StockingHemDrag(Camera camera, StockingPatch patch, Wardrobe wardrobe, TornYarn yarn)
    {
        this.camera = camera;
        this.patch = patch;
        this.wardrobe = wardrobe;
        this.yarn = yarn;
    }

    public void Begin(StockingSurface.Hit hit, Vector2 pixel)
    {
        float nextU = StockingDamage.U(hit.bind);
        float carry = settling
            ? HosieryStyle.GripOffset(hit.bind.w, nextU, new Vector4(GripU, Bind.w, LocalOffset, Tension))
            : 0;
        settling = sliding = false;
        velocity = slipDirection = slipSpeed = 0;
        Grip = hit;
        GripU = nextU;
        origin = pixel;
        gripHeight = contactTarget = hit.bind.y;
        band = wardrobe.HemHeight(Bind.w);
        float startingContact = band + carry;
        rawTop = previousTarget = startingContact;
        gripMaterial = HosieryStyle.MaterialHeight(gripHeight, wardrobe.Current.Top, startingContact);
        rolledGrip = wardrobe.Current.Top - gripMaterial > .0645f;
        // A thick bundle is held through its layers. Keep the same place in its
        // cross section while it rolls out, rather than changing to a lower yarn.
        rollDepth = (startingContact - gripHeight) / HosieryStyle.FoldWidth(wardrobe.Current.Top - startingContact);
        knee = patch.KneeHeight(Bind.w);
        LocalOffset = carry;
        Tension = Mathf.Clamp01(Mathf.Abs(carry) / Breakaway(band, Mathf.Sign(carry)));
        radial = hit.world - patch.LegCenter(Bind.w, gripHeight);
        // Measure the projected pixels per metre on each bone at the grip depth.
        // This also works after camera zoom, rotation and a change of pose.
        const float span = .1f;
        Vector2 center = Project(knee);
        Vector2 upper = (Project(knee + span) - center) / span;
        Vector2 lower = (center - Project(knee - span)) / span;
        Vector2 direction = upper.normalized + lower.normalized;
        screenUp = direction.sqrMagnitude > .01f ? direction.normalized : Vector2.up;
        Vector2 screenSpan = camera.WorldToScreenPoint(hit.world + camera.transform.up * span);
        minimumScale = Mathf.Max(1f, (screenSpan - pixel).magnitude / span * .35f);
        upperScale = Mathf.Max(minimumScale, Vector2.Dot(upper, screenUp));
        lowerScale = Mathf.Max(minimumScale, Vector2.Dot(lower, screenUp));
        projectionOffset = Vector2.Dot(Project(gripHeight) - pixel, screenUp);
        SetHeld(true);
    }

    Vector2 Project(float height)
    {
        // Resample the current leg surface: a thigh radius or world-space
        // radial captured at mouse-down is wrong once the cuff reaches the calf.
        if (!yarn.TryHemContact(Bind.w, GripU, height, out Vector3 world))
            world = patch.LegCenter(Bind.w, height) + radial;
        return camera.WorldToScreenPoint(world);
    }

    float ContactHeight(float hem)
    {
        float top = wardrobe.Current.Top;
        return rolledGrip ? hem - rollDepth * HosieryStyle.FoldWidth(top - hem)
                          : HosieryStyle.WornHeight(gripMaterial, top, hem);
    }

    float HemAtContact(float height)
    {
        // Solve the same material mapping used to draw the cuff. Moving H by
        // the pointer's distance directly made compressed courses lag the hand.
        const float low = 0, high = .85f;
        float bottom = ContactHeight(low), top = ContactHeight(high);
        if (height < bottom)
            return low + (height - bottom) * .01f / Mathf.Max(.00001f, ContactHeight(low + .01f) - bottom);
        if (height > top)
            return high + (height - top) * .01f / Mathf.Max(.00001f, top - ContactHeight(high - .01f));
        float a = low, b = high;
        for (int i = 0; i < 20; ++i)
        {
            float middle = .5f * (a + b);
            if (ContactHeight(middle) < height) a = middle;
            else b = middle;
        }
        return .5f * (a + b);
    }

    float PointerHeight(Vector2 pixel)
    {
        float desired = Vector2.Dot(pixel, screenUp) + projectionOffset;
        float height = contactTarget;
        // A few local projection corrections account for perspective, calf
        // taper and the leg reaction. Outside the foot, extrapolate the end
        // tangent so a final release can still complete the removal gesture.
        for (int i = 0; i < 3; ++i)
        {
            float sample = Mathf.Clamp(height, .06f, .81f);
            Vector2 projected = Project(sample);
            float error = desired - Vector2.Dot(projected, screenUp);
            if (Mathf.Abs(error) < .025f) return sample;
            float step = error > 0 ? .006f : -.006f;
            float scale = Vector2.Dot(Project(sample + step) - projected, screenUp) / step;
            if (scale < minimumScale * .5f) scale = sample >= knee ? upperScale : lowerScale;
            height = sample + error / scale;
        }
        return height;
    }

    // Returns true once when a sideways pull starts on actual fabric. Wait for
    // a centimetre of travel before choosing, then keep the gesture locked.
    public bool Drag(Vector2 pixel)
    {
        Vector2 travel = pixel - origin;
        float along = Vector2.Dot(travel, screenUp);
        float startScale = gripHeight >= knee ? upperScale : lowerScale;
        contactTarget = PointerHeight(pixel);
        rawTop = HemAtContact(contactTarget);
        if (!sliding)
        {
            float threshold = Mathf.Max(2f, startScale * .012f);
            if (travel.sqrMagnitude < threshold * threshold)
            {
                SetGripShape(BoundedTarget);
                return false;
            }
            float across = Mathf.Abs(travel.x * screenUp.y - travel.y * screenUp.x);
            if (Grip.cloth && across > 1.7f * Mathf.Abs(along))
            {
                Release(true);
                return true;
            }
            sliding = true;
        }
        return false;
    }

    // Static friction holds the far side of the opening until the grip has
    // stretched the knit. Running friction is lower, so the band can catch up.
    float Breakaway(float height, float direction)
    {
        float overKnee = Mathf.Clamp01(1f - Mathf.Abs(height - knee) / .083f);
        float overCalf = Mathf.Clamp01(1f - Mathf.Abs(height - (knee - .14f)) / .095f);
        float rolled = Mathf.InverseLerp(wardrobe.Current.Top, wardrobe.AnkleHem, height);
        return .037f + .022f * Mathf.SmoothStep(0, 1, overKnee)
            + (direction > 0 ? .014f : .007f) * Mathf.SmoothStep(0, 1, overCalf) + .007f * rolled;
    }

    float BoundedTarget => Mathf.Clamp(rawTop, wardrobe.AnkleHem - .065f, wardrobe.HighHem + .05f);

    void AdvanceBand(float target, float h)
    {
        float stretch = target - band;
        float direction = Mathf.Sign(stretch);
        float staticStretch = Breakaway(band, direction);
        if (slipDirection * stretch <= 0f)
        {
            velocity = 0;
            if (Mathf.Abs(stretch) < staticStretch)
            {
                slipDirection = 0;
                return;
            }
            slipDirection = direction;
        }

        // Integrate the spring and viscous damping with small substeps. As
        // soon as friction arrests this slip, the opening sticks again.
        float kineticStretch = .36f * staticStretch;
        float spring = 850f * (stretch - slipDirection * kineticStretch);
        velocity = (velocity + spring * h) / (1f + 21f * h);
        if (velocity * slipDirection <= 0)
        {
            velocity = slipDirection = 0;
            return;
        }

        float next = band + velocity * h;
        if ((target - next) * slipDirection <= 0)
        {
            next = target;
            velocity = slipDirection = 0;
        }
        // At the yarn's extension limit a fast hand has to carry the band.
        next = Mathf.Clamp(next, target - .078f, target + .078f);
        band = Mathf.Clamp(next, wardrobe.AnkleHem, wardrobe.HighHem);
        if (band != next) velocity = slipDirection = 0;
    }

    void AdvanceHeld(float dt)
    {
        float target = BoundedTarget;
        float previousBand = band;
        int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 180f), 1, 36);
        float h = dt / steps;
        for (int i = 1; i <= steps; ++i)
            AdvanceBand(Mathf.Lerp(previousTarget, target, (float)i / steps), h);
        previousTarget = target;
        slipSpeed = Mathf.Abs(band - previousBand) / Mathf.Max(.0001f, dt);
        wardrobe.SlideHem(Bind.w, band);
        SetGripShape(target);
    }

    void SetGripShape(float target)
    {
        float stretch = target - band;
        LocalOffset = Mathf.Clamp(stretch, wardrobe.AnkleHem - .013f - band, wardrobe.HighHem + .01f - band);
        Tension = Mathf.Clamp01(Mathf.Abs(stretch) / Breakaway(band, Mathf.Sign(stretch)));
    }

    public void Tick(float dt)
    {
        if (dt <= 0) return;
        previousDt = Mathf.Min(dt, .2f);
        if (Held && sliding)
            AdvanceHeld(previousDt);
        else if (settling)
        {
            // The pinch relaxes almost completely in a quarter of a second.
            // Only a few millimetres of residual garment motion survive release.
            releaseTime += dt;
            float t = 23f * releaseTime;
            float remaining = t < 8f ? (1f + t) * Mathf.Exp(-t) : 0;
            band = releasedBand + releaseTravel * (1f - remaining);
            wardrobe.SlideHem(Bind.w, band);
            LocalOffset = releasedOffset * remaining;
            Tension = releasedTension * remaining;
            settling = remaining > 0;
        }
    }

    public Vector2 HandPixel
    {
        get
        {
            return Project(ContactHeight(band + LocalOffset));
        }
    }
    public Vector3 LegTravel => patch.LegCenter(Bind.w, ContactHeight(band + LocalOffset))
                              - patch.LegCenter(Bind.w, ContactHeight(band));

    public void Release(bool cancel)
    {
        if (!Held && !cancel) return;
        settling = false;
        if (Held && !cancel)
        {
            if (sliding && rawTop < wardrobe.AnkleHem - .075f)
                wardrobe.RemoveStocking(Bind.w);
            else
            {
                // A touch may report its last movement only at finger-up.
                if (sliding && !Mathf.Approximately(previousTarget, BoundedTarget))
                    AdvanceHeld(previousDt);
                releasedBand = band;
                releasedOffset = LocalOffset;
                releasedTension = Tension;
                float coast = Mathf.Min(Mathf.Abs(velocity) * .018f, Mathf.Min(Mathf.Abs(LocalOffset) * .4f, .012f));
                releaseTravel = velocity * LocalOffset > 0 ? Mathf.Sign(velocity) * coast : 0;
                releaseTravel = Mathf.Clamp(releaseTravel, wardrobe.AnkleHem - band, wardrobe.HighHem - band);
                releaseTime = 0;
                settling = Mathf.Abs(LocalOffset) > .0001f || Tension > .001f;
            }
        }
        SetHeld(false);
        sliding = false;
        if (!settling) LocalOffset = Tension = 0;
    }
}
