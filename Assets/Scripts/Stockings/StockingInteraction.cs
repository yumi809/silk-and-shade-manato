using System;
using UnityEngine;

public sealed class StockingInteraction : IDisposable
{
    readonly Camera camera;
    readonly StockingSurface surface;
    readonly StockingDamage damage = new StockingDamage();
    readonly StockingPatch patch;
    readonly PinchGlove glove;
    readonly TornYarn yarn;
    readonly StockingHemDrag hem;
    internal readonly FabricAudio audio;
    readonly WardrobePanel panel;
    public readonly Wardrobe wardrobe;
    public readonly CharacterDrag body;
    Vector2 origin, last, direction;
    Plane dragPlane;
    Vector3 start, stockingDrag;
    float nextHover, hemPointerSpeed;
    Vector4 hemGrip;
    bool hovering, suppressGlove;
    bool fabricVisible = true;

    internal void CaptureScreenshot() => panel.Capture();
    internal void ToggleInterface() => panel.ToggleVisibility();
    internal void SetCharacterLoading(bool value) => panel.SetCharacterLoading(value);
    internal void SetCharacter(string id, StarRailWardrobeActor alternate, ShowcaseActor exhibit) => panel.SetCharacter(id, alternate, exhibit);
    internal void TickPanel() => panel?.Tick();
    internal void SetWallpaperPresentation(bool interactive) => panel.SetWallpaperPresentation(interactive);
    internal void CaptureWallpaperControls(WallpaperSnapshot state) => panel.CaptureWallpaperControls(state);
    internal void RestoreWallpaperControls(WallpaperSnapshot state) => panel.RestoreWallpaperControls(state);

    internal void SuppressGlove(bool value)
    {
        suppressGlove = value;
        if (value) glove.Hide();
    }
    public void UnlockAudio() => audio.Unlock();
    public int Count => damage.Count;
    public bool Held => hem.Held || patch.Held || body.Held;

    // Host mode: no default Keqing actor in the scene. The host owns only the
    // shared UI, audio and gesture cursor; every character is a
    // StarRailWardrobeActor with its own interaction. Surface, patch, yarn, hem
    // and body stay null and are never reached (CameraController never treats
    // the host as the active actor).
    internal bool IsHost => surface == null;
    float hostWind = .62f;
    internal float Wind
    {
        get => body?.skirt != null ? body.skirt.Wind : hostWind;
        set { if (body?.skirt != null) body.skirt.Wind = value; else hostWind = value; }
    }
    internal bool ShowingTPose => body != null && body.ShowingTPose;

    internal static StockingInteraction Host(Camera camera) => new StockingInteraction(camera);

    StockingInteraction(Camera camera)
    {
        this.camera = camera;
        glove = new PinchGlove();
        audio = new FabricAudio(camera);
        wardrobe = new Wardrobe(damage, null);
        panel = new WardrobePanel(camera, this, null);
    }

    public StockingInteraction(Camera camera, Transform actor, CharacterDrag character = null)
        : this(camera, new StockingSurface(actor), character ?? new CharacterDrag(actor), null)
    {
        panel = new WardrobePanel(camera, this, actor.Find("Lining").GetComponent<SkinnedMeshRenderer>());
    }

    internal StockingInteraction(Camera camera, StockingSurface surface, CharacterDrag character, FabricAudio sharedAudio, float hemScale = 1f)
    {
        this.camera = camera;
        this.surface = surface;
        character.BindBodice(surface);
        patch = new StockingPatch(surface, damage);
        glove = new PinchGlove();
        yarn = new TornYarn(surface, damage);
        audio = sharedAudio ?? new FabricAudio(camera);
        wardrobe = new Wardrobe(damage, patch, hemScale);
        hem = new StockingHemDrag(camera, patch, wardrobe, yarn);
        body = character;
    }

    internal void ToggleTPose()
    {
        if (IsHost) return;
        Cancel();
        body.ToggleTPose();
    }

    public void SelectStyle(int index)
    {
        if (IsHost) return;
        Cancel();
        wardrobe.Select(index);
        yarn.SetHemCoverage(wardrobe.Current.Top, wardrobe.HemOffsets);
        yarn.Update(0, patch);
        panel?.Refresh();
    }

    internal void SetFabricVisible(bool visible)
    {
        fabricVisible = visible;
        yarn.SetVisible(visible);
        if (visible) patch.Sync();
        else
        {
            surface.body.SetHemCoverage(1, default, default, false);
            surface.body.renderer.SetPropertyBlock(null);
        }
    }

    public void ReleaseAll() => body.skirt.Clear();
    public void ReleasePin(int index)
    {
        if (index < body.skirt.Count)
            body.skirt.Unpin(body.skirt.PinId(index));
    }

    public bool CanGrab(StockingSurface.Hit hit)
    {
        return (fabricVisible && (hit.hem || hit.cloth)) || body.CanGrabGarment(hit);
    }

    public void Pin()
    {
        if (body.Pin())
        {
            audio.End(false,true);
        }
    }

    public StockingSurface.Hit Pick(Vector2 pixel) => surface.Pick(camera.ScreenPointToRay(pixel), damage, wardrobe.HemOffsets, hemGrip);

    void SyncHem()
    {
        hemGrip = hem.LocalOffset == 0 && hem.Tension == 0 ? Vector4.zero :
            new Vector4(hem.GripU, hem.Bind.w, hem.LocalOffset, hem.Tension);
        patch.SetHemState(wardrobe.HemOffsets, hemGrip);
        yarn.SetHemGrip(hemGrip);
    }
    Vector3 PlanePoint(Vector2 pixel)
    {
        var ray = camera.ScreenPointToRay(pixel);
        return dragPlane.Raycast(ray, out float d) ? ray.GetPoint(d) : start;
    }

    internal void BeginPointer(Vector2 pixel, float separation = 0)
    {
        glove.FaceContact(camera, pixel, separation, true);
        glove.Begin(pixel);
        origin = last = pixel;
        direction = Vector2.zero;
        hovering = false;
    }

    public void Begin(StockingSurface.Hit hit, Vector2 pixel)
    {
        if (!CanGrab(hit))
            return;

        bool stocking = hit.hem || hit.cloth;
        BeginPointer(pixel, stocking ? patch.ScreenSeparation(camera,hit) : 0);
        dragPlane = new Plane(camera.transform.forward, hit.world);
        start = PlanePoint(pixel);
        if (hit.hem)
        {
            patch.Stop();
            hemPointerSpeed = 0;
            hem.Begin(hit, pixel);
        }
        else if (hit.cloth)
        {
            stockingDrag = Vector3.zero;
            patch.Begin(hit);
        }
        else
        {
            if (fabricVisible) patch.Stop();
            body.Begin(hit);
        }

        audio.Begin(stocking);
    }

    public void Drag(Vector2 pixel, bool pressed)
    {
        if (!Held) return;
        if (hem.Held && hem.Drag(pressed ? pixel : hem.ReleasePixel(last)))
        {
            SyncHem();
            stockingDrag = Vector3.zero;
            patch.Begin(hem.Grip);
        }
        if (!pressed)
        {
            if (hem.Held)
            {
                hem.Release(false);
                SyncHem();
                body.stockingLegs.Release(false);
            }
            else if (body.Held) body.Release();
            else
            {
                patch.Release();
                body.stockingLegs.Release(false);
            }
            audio.End(false);
            return;
        }

        direction = pixel-origin;
        float dt = Mathf.Max(Time.unscaledDeltaTime,.001f);
        float speed = (pixel-last).magnitude/(dt*camera.pixelHeight);
        last = pixel;
        Vector3 delta = PlanePoint(pixel)-start;
        if (body.Held) body.Drag(delta);
        else if (patch.Held) stockingDrag = delta;
        if (hem.Held) hemPointerSpeed = speed;
        else audio.Drag(speed, patch.Held ? patch.Tension : 0, dt);
    }

    public void Update(Vector2 pixel, bool allowHover)
    {
        // Match the fixed-step solver budget during slow frames and offline capture.
        float frameTime = Time.captureDeltaTime > 0 ? Time.captureDeltaTime : Time.unscaledDeltaTime;
        float dt = Mathf.Min(.05f, frameTime);
        if (fabricVisible) TickStockings(dt, frameTime);
        else body.Tick(dt, frameTime);
        audio.Tick(dt,Held);
        UpdatePointer(pixel, allowHover, dt);
    }

    void TickStockings(float dt, float frameTime)
    {
        hem.Tick(Mathf.Min(.2f, frameTime));
        SyncHem();
        if (hem.Held)
            audio.Drag(Mathf.Max(.20f * hemPointerSpeed, hem.SlipSpeed), hem.Tension, dt);
        bool bracing = patch.Held && !body.ShowingTPose;
        Vector3 baseContact = Vector3.zero;
        if (bracing)
        {
            baseContact = patch.SkinContact;
            body.stockingLegs.Pull(patch.BindPoint, stockingDrag, patch.RelativeTension(stockingDrag.magnitude));
        }
        else if (hem.Held && !body.ShowingTPose)
            body.stockingLegs.Pull(hem.Bind, hem.LegTravel, .62f * hem.Tension);
        body.Tick(dt, frameTime);
        if (patch.Active)
        {
            patch.Follow(body.ShowingTPose);
            if (patch.Held)
            {
                // The glove already displaced this part of the leg. Only the
                // remaining screen-plane travel stretches the fabric itself.
                Vector3 motion = bracing ? Vector3.ProjectOnPlane(patch.Anchor - baseContact, dragPlane.normal) : Vector3.zero;
                if (patch.Pull(stockingDrag - motion, stockingDrag.magnitude, frameTime))
                {
                    body.stockingLegs.Release(true);
                    audio.End(true);
                    nextHover = Time.unscaledTime + .24f;
                }
            }
            patch.Tick(dt);
        }
        else
        {
            if (surface.body.HasPressure) patch.ApplyBody();
            if (!body.Held && !hem.Held)
            {
                patch.PrepareIdle();
                yarn.PrepareIdle();
            }
        }

        yarn.SetHemCoverage(wardrobe.Current.Top, wardrobe.HemOffsets);
        yarn.Update(dt, patch);
    }

    internal void UpdatePointer(Vector2 pixel, bool allowHover, float dt, StarRailWardrobeActor captured = null)
    {
        bool fitted = captured && captured.HoldingBodice;
        if (suppressGlove || !allowHover || fitted || (!captured && (patch.Active || body.Held || hem.Held)))
            hovering = false;
        else if (Time.unscaledTime >= nextHover)
        {
            var hit = captured ? default : Pick(pixel);
            hovering = captured ? captured.HoverBodice(camera, pixel) : CanGrab(hit);
            if (hovering) glove.FaceContact(camera,pixel,(hit.hem || hit.cloth) ? patch.ScreenSeparation(camera,hit) : 0,false);
            nextHover = Time.unscaledTime + .055f;
        }

        panel?.Tick();
        bool gripping = captured ? fitted : hem.Held || body.Held || patch.Pinched;
        bool show = !suppressGlove && (gripping || hovering);
        Vector3 pin = pixel;
        if (fitted)
        {
            pin = camera.WorldToScreenPoint(captured.BodiceContact);
            direction = pixel - origin;
        }
        else if (gripping)
            pin = hem.Held ? (Vector3)hem.HandPixel : camera.WorldToScreenPoint(body.Held ? body.Contact : patch.Pin);
        glove.Show(camera, pin, show, gripping, direction, dt);
        bool systemPointer = !show && !glove.CoversPointer(pixel);
        if (Cursor.visible != systemPointer)
            Cursor.visible = systemPointer;
    }

    public void Cancel()
    {
        hem.Release(true);
        if (fabricVisible) SyncHem();
        body.BeforeAnimation();
        body.stockingLegs.Clear();
        body.Release();
        body.ResetOutfit();
        if (fabricVisible) patch.Stop();
        audio.Cancel();
        HidePointer();
    }

    internal void HidePointer()
    {
        glove.Hide();
        hovering = false;
        nextHover = 0;
        Cursor.visible = true;
    }

    public void Undo()
    {
        Cancel();
        damage.Undo();
        yarn.Update(0, patch);
        patch.Sync();
        panel?.Tick();
    }

    public void Repair()
    {
        Cancel();
        damage.Repair();
        yarn.Update(0, patch);
        patch.Sync();
        panel?.Tick();
    }

    public void Dispose()
    {
        hem?.Release(true);
        Cursor.visible = true;
        yarn?.Dispose();
        body?.Bodice?.Dispose();
        patch?.Dispose();
        damage.Dispose();
        glove.Dispose();
        body?.BeforeAnimation();
        if (panel != null) { panel.Dispose(); audio.Dispose(); }
    }
}
