using UnityEngine;
using UnityEngine.InputSystem;

// Minimal viewer for a baked StarRailWardrobeActor without the Keqing default
// stage: left drag turns the character, right drag orbits the camera height,
// wheel zooms, R resets. Also drives the actor's idle pose.
public sealed class ActorPreviewOrbit : MonoBehaviour
{
    public Transform stage;
    public StarRailWardrobeActor actor;
    public float height = 2f;
    public float distance = 3.2f;

    public float yaw, pitch = 4f, zoom = 1f, focusY = .62f;

    void Start()
    {
        if (actor) actor.BindSharedStage();
        Apply();
    }

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse != null)
        {
            var delta = mouse.delta.ReadValue();
            if (mouse.leftButton.isPressed) yaw -= delta.x * .4f;
            if (mouse.rightButton.isPressed)
            {
                pitch = Mathf.Clamp(pitch - delta.y * .2f, -25f, 45f);
                focusY = Mathf.Clamp(focusY + delta.y * .0015f, .1f, .95f);
            }
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0) zoom = Mathf.Clamp(zoom * (wheel > 0 ? .9f : 1.1f), .25f, 1.6f);
        }
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.rKey.wasPressedThisFrame) { yaw = 0; pitch = 4f; zoom = 1f; focusY = .62f; }
        if (actor) actor.Tick(Time.deltaTime);
        Apply();
    }

    public void Apply()
    {
        if (stage) stage.localRotation = Quaternion.Euler(0, yaw, 0);
        var focus = new Vector3(0, height * focusY, 0);
        var direction = Quaternion.Euler(pitch, 180f, 0) * Vector3.back;
        transform.position = focus - direction * distance * zoom;
        transform.rotation = Quaternion.LookRotation(direction);
    }
}
