using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
internal static class KeqingIdlePreview
{
    const string Folder = "Assets/AssetsRaw/KeQin/Idle/";
    const string MenuRoot = "Tools/Keqing/待机试播/";
    const string SelectionKey = "Keqing.IdlePreview";
    static AnimatorOverrideController preview;

    static KeqingIdlePreview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                string selection = SessionState.GetString(SelectionKey, "");
                if (selection.Length > 0)
                    Apply(selection);
            }
            else if (state == PlayModeStateChange.ExitingPlayMode && preview)
            {
                RestoreController();
            }
        };
    }

    [MenuItem(MenuRoot + "轻柔歪头")]
    static void Soft() => Choose("SoftIdle");

    [MenuItem(MenuRoot + "侧目环顾")]
    static void Glance() => Choose("GlanceIdle");

    [MenuItem(MenuRoot + "自然换重心")]
    static void Shift() => Choose("WeightShiftIdle");

    [MenuItem(MenuRoot + "恢复默认待机")]
    static void Reset()
    {
        SessionState.EraseString(SelectionKey);
        if (EditorApplication.isPlaying)
            RestoreController();
    }

    [MenuItem(MenuRoot + "旧版待机")]
    static void Original() => Choose("Idle");

    static Animator Actor()
    {
        var camera = Camera.main;
        var controller = camera ? camera.GetComponent<CameraController>() : null;
        if (!controller || !controller.rotateObject)
            return null;
        var actor = controller.rotateObject.Find("keQing2");
        return actor ? actor.GetComponent<Animator>() : null;
    }

    static void Choose(string name)
    {
        if (EditorApplication.isPlaying && !Apply(name))
            return;
        SessionState.SetString(SelectionKey, name);
        if (!EditorApplication.isPlaying)
            Debug.Log("进入播放模式后试播 " + name);
    }

    static bool Apply(string name)
    {
        var actor = Actor();
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + name + ".anim");
        var original = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Folder + "Keqing.controller");
        if (!actor || !clip || !original)
        {
            Debug.LogWarning("无法试播 " + name + "，请检查 Main 场景中的刻晴和待机资源。");
            return false;
        }

        if (!preview)
            preview = new AnimatorOverrideController(original) { hideFlags = HideFlags.DontSave };
        preview[original.animationClips[0].name] = clip;
        actor.runtimeAnimatorController = preview;
        actor.Play("Idle", 0, 0);
        return true;
    }

    static void RestoreController()
    {
        var actor = Actor();
        if (actor && actor.runtimeAnimatorController == preview && preview)
            actor.runtimeAnimatorController = preview.runtimeAnimatorController;
        if (preview)
            Object.DestroyImmediate(preview);
        preview = null;
    }
}
