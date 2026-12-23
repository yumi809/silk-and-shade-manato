using System.Collections.Generic;
using UnityEngine;

// Inside a real room there is no space for the camera's usual 5 m: it would
// sit behind a wall. This keeps the camera within StageBackdrop's limit of
// the focus and widens the lens to keep the same framing. The camera rig
// itself is untouched: its position is put back before the next frame.
[DefaultExecutionOrder(900), RequireComponent(typeof(Camera))]
public sealed class CameraRoomFit : MonoBehaviour
{
    public static string Debug_;
    HashSet<Renderer> hidden = new HashSet<Renderer>(), blocking = new HashSet<Renderer>();
    readonly List<(Renderer, float)> furniture = new List<(Renderer, float)>();
    Camera view;
    CameraController rig;
    float baseFov;
    bool moved;
    Vector3 rigPosition, shownPosition;

    void Awake()
    {
        view = GetComponent<Camera>();
        rig = GetComponent<CameraController>();
        baseFov = view.fieldOfView;
    }

    // Give the camera back to the rig now (tools that move it between frames).
    public void Restore()
    {
        if (moved && (transform.position - shownPosition).sqrMagnitude < 1e-8f) transform.position = rigPosition;
        moved = false;
    }

    void Update() => Restore();

    void LateUpdate()
    {
        if (!rig) { view.fieldOfView = baseFov; return; }
        float limit = StageBackdrop.MaxCameraDistance;
        // The point looked at, at the rig focus's depth: scripted cameras
        // (the reel, tools) move the camera without telling the rig.
        Vector3 forward = transform.forward;
        Vector3 focus = transform.position + forward * Mathf.Max(.5f, Vector3.Dot(rig.Focus - transform.position, forward));
        Vector3 offset = transform.position - focus;
        float d = offset.magnitude;
        blocking.Clear();
        if (StageBackdrop.RoomActive && d > 1e-3f)
        {
            // Walls stop the camera a little in front of them; furniture
            // between the camera and him is hidden while it is in the way.
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            foreach (var hit in Physics.SphereCastAll(focus, .15f, offset / d, d, 1 << StageBackdrop.RoomLayer, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance <= 0) continue;
                if (StageBackdrop.IsWall(hit.collider)) limit = Mathf.Min(limit, Mathf.Max(1.2f, hit.distance - .1f));
                else if (hit.collider.TryGetComponent<Renderer>(out var r)) furniture.Add((r, hit.distance));
            }
            Physics.queriesHitBackfaces = backfaces;
            foreach (var (r, at) in furniture) if (at < limit) blocking.Add(r);
            furniture.Clear();
        }
        foreach (var r in hidden) if (r && !blocking.Contains(r)) r.forceRenderingOff = false;
        foreach (var r in blocking) r.forceRenderingOff = true;
        (hidden, blocking) = (blocking, hidden);
#if UNITY_EDITOR
        Debug_ = $"d={d:F2} limit={limit:F2} hidden={hidden.Count}";
#endif
        if (d <= limit + 1e-3f || d < 1e-3f) { view.fieldOfView = baseFov; return; }
        rigPosition = transform.position;
        shownPosition = focus + offset / d * limit;
        transform.position = shownPosition;
        moved = true;
        float half = Mathf.Atan(Mathf.Tan(baseFov * .5f * Mathf.Deg2Rad) * d / limit) * Mathf.Rad2Deg;
        view.fieldOfView = Mathf.Min(2 * half, 75);
    }
}
