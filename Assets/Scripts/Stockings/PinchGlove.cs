using System;
using UnityEngine;

// Screen-space cursor. The transform origin is the contact point in every
// pose, so neither mirroring nor a wrist turn can move the grip off the cloth.
public sealed class PinchGlove : IDisposable
{
    readonly GameObject overlay;
    readonly RectTransform pivot;
    readonly CanvasRenderer canvas;
    readonly Material material;
    readonly Mesh mesh;
    readonly Texture2D hover, pinch, release;
    readonly Vector3[] vertices = new Vector3[GlovePoses.Hover.Length];
    float pose, opacity, angle, releaseTime;
    int side = 1, segment;
    float lastBlend = -1;
    bool wasHeld, finishPinch;
    public bool Visible => overlay.activeSelf;
    public bool CoversPointer(Vector2 pixel) => Visible && (pivot.anchoredPosition-pixel).sqrMagnitude < 36;

    static Texture2D Icon(string name)
    {
        var icon = Resources.Load<Texture2D>("Stockings/Glove/" + name);
        return icon ? icon : Dot();
    }

    // The hand icons are not in the repository: a soft round cursor instead.
    static Texture2D dot;
    static Texture2D Dot()
    {
        if (dot) return dot;
        const int n = 64;
        dot = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Round cursor", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int i = 0; i < px.Length; i++)
        {
            float d = new Vector2(i % n - 31.5f, i / n - 31.5f).magnitude / 32;
            px[i] = new Color(1, 1, 1, Mathf.Clamp01((.62f - Mathf.Abs(d - .3f) * 2.2f) * 4));
        }
        dot.SetPixels32(px);
        dot.Apply(false, true);
        return dot;
    }

    public PinchGlove()
    {
        hover = Icon("Hover");
        pinch = Icon("Pinch");
        release = Icon("Release");
        material = new Material(Resources.Load<Shader>("Stockings/Glove"));
        overlay = new GameObject("Gesture cursor",typeof(RectTransform),typeof(Canvas));
        overlay.SetActive(false);
        var layer = overlay.GetComponent<Canvas>();
        layer.renderMode = RenderMode.ScreenSpaceOverlay;
        layer.sortingOrder = 32000;
        layer.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
        // No raycaster: the cursor must never intercept the clothing or UI.
        var icon = new GameObject("Contact",typeof(RectTransform),typeof(CanvasRenderer));
        pivot = (RectTransform)icon.transform;
        pivot.SetParent(overlay.transform,false);
        pivot.anchorMin = pivot.anchorMax = Vector2.zero;
        pivot.sizeDelta = Vector2.one*2;
        canvas = icon.GetComponent<CanvasRenderer>();
        mesh = new Mesh { name = "Glove transition" };
        mesh.MarkDynamic();
        mesh.vertices = vertices;
        mesh.uv = GlovePoses.Hover;
        mesh.triangles = GlovePoses.Triangles;
        // The initial vertices coincide until the first pose is evaluated.
        // Use a fixed bound covering the whole drawing for every transition.
        mesh.bounds = new Bounds(Vector3.zero,new Vector3(2,2,.01f));
    }

    // Negative opens past hover on release, positive closes the pinch.
    // Warp the two drawings to matching landmarks before blending their ink.
    void DrawPose()
    {
        int next = pose < 0 ? -1 : 1;
        float blend = Mathf.SmoothStep(0,1,Mathf.Abs(pose));
        if (segment == next && lastBlend == blend) return;
        var target = next < 0 ? GlovePoses.Release : GlovePoses.Pinch;
        if (segment != next)
        {
            mesh.uv2 = target;
            material.SetTexture("_NextTex",next < 0 ? release : pinch);
            segment = next;
        }
        for (int i=0;i<vertices.Length;i++)
            vertices[i] = Vector2.Lerp(GlovePoses.Hover[i],target[i],blend)-GlovePoses.Hotspot;
        mesh.vertices = vertices;
        material.SetFloat("_Mix",Mathf.SmoothStep(0,1,Mathf.InverseLerp(.24f,.76f,blend)));
        canvas.SetMesh(mesh);
        lastBlend = blend;
    }

    public void FaceContact(Camera camera,Vector2 pixel,float separation,bool starting)
    {
        float size=Mathf.Clamp(camera.pixelHeight*.113f,58,116);
        float x=pixel.x-camera.pixelRect.x;
        float width=camera.pixelWidth;
        // Near a side-on view keep the last stable orientation. Only override
        // the outward direction if the wrist would be clipped by the viewport.
        if (Mathf.Abs(separation)>size*.12f)
            side=separation<0 ? -1 : 1;
        else if (starting || !Visible || Mathf.Abs(x-width*.5f)>size*.32f)
            side=x<width*.5f ? -1 : 1;
        if (x<size*.94f) side=1;
        else if (x>width-size*.94f) side=-1;
    }

    // Finish the pinch even if press and release arrive in one input frame.
    public void Begin(Vector2 pixel)
    {
        finishPinch = true;
        pivot.anchoredPosition = pixel;
    }

    public void Show(Camera camera, Vector3 point, bool visible, bool held, Vector2 direction, float dt)
    {
        bool closing = held || finishPinch;
        if (closing) releaseTime = 0;
        else if (wasHeld) releaseTime = .155f;
        bool opening = releaseTime > 0;
        bool appearing = !Visible;
        if (appearing && !visible && !closing) return;

        float size = Mathf.Clamp(camera.pixelHeight*.113f,58,116);
        if (visible) pivot.anchoredPosition=point;

        // If the pointer leaves the cloth, finish opening at the last physical
        // contact. A new grab can reverse the current motion on any frame.
        float goal = closing ? 1 : opening ? -1 : visible ? 0 : pose;
        float speed = closing ? (held ? 15 : 28) : opening ? 18 : 10;
        pose = Mathf.MoveTowards(pose,goal,speed*dt);
        opacity = Mathf.MoveTowards(opacity,visible || opening || closing ? 1 : 0,dt*11);
        releaseTime = Mathf.Max(0,releaseTime-dt);
        if (pose >= 1) finishPinch = false;
        wasHeld = closing;
        if (opacity <= 0)
        {
            Hide();
            return;
        }
        if (appearing)
        {
            overlay.SetActive(true);
            canvas.SetMaterial(material,hover);
            lastBlend = -1;
        }
        float targetAngle = held ? side*16*direction.y/Mathf.Max(36,direction.magnitude) : 0;
        angle = Mathf.LerpAngle(angle,targetAngle,1-Mathf.Exp(-23*dt));
        pivot.localRotation = Quaternion.Euler(0,0,angle);
        pivot.localScale = new Vector3(side*size,size,1);
        material.SetFloat("_Opacity",opacity);
        DrawPose();
    }

    public void Hide()
    {
        wasHeld = finishPinch = false;
        pose = opacity = angle = releaseTime = 0;
        if (overlay) overlay.SetActive(false);
    }

    public void Dispose()
    {
        UnityEngine.Object.Destroy(overlay);
        UnityEngine.Object.Destroy(mesh);
        UnityEngine.Object.Destroy(material);
    }
}
