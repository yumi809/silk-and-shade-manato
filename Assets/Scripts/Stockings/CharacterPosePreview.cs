using UnityEngine;

// Capture the authored skeleton before Animator samples the first idle frame.
internal sealed class CharacterPosePreview
{
    readonly Transform actor;
    readonly Animator animator;
    readonly Transform[] bones;
    readonly Pose[] rest, animated;
    readonly Transform[] leftArm, rightArm;
    readonly SkinnedMeshRenderer[] eyes;
    readonly int[] blinkIndices;
    readonly float[] openEyes;
    bool keepState;

    public bool Showing { get; private set; }

    public CharacterPosePreview(Transform actor, System.Collections.Generic.Dictionary<string, Transform> rig)
    {
        this.actor = actor;
        animator = actor.GetComponent<Animator>();
        bones = rig["Root"].GetComponentsInChildren<Transform>(true);
        rest = new Pose[bones.Length];
        animated = new Pose[bones.Length];
        Capture(rest);
        leftArm = Arm("L");
        rightArm = Arm("R");
        Transform[] Arm(string side) => new[] {
            rig["Arm" + side], rig["Elbow" + side], rig["Hand" + side], rig["Middle" + side]
        };

        eyes = new[] { actor.Find("face").GetComponent<SkinnedMeshRenderer>(),
                       actor.Find("hair").GetComponent<SkinnedMeshRenderer>() };
        blinkIndices = new int[eyes.Length];
        openEyes = new float[eyes.Length];
        for (int i = 0; i < eyes.Length; i++)
        {
            blinkIndices[i] = eyes[i].sharedMesh.GetBlendShapeIndex("Blink");
            if (blinkIndices[i] >= 0)
                openEyes[i] = eyes[i].GetBlendShapeWeight(blinkIndices[i]);
        }
    }

    void Capture(Pose[] output)
    {
        for (int i = 0; i < bones.Length; i++)
            output[i] = new Pose(bones[i].localPosition, bones[i].localRotation);
    }

    void Apply(Pose[] pose)
    {
        for (int i = 0; i < bones.Length; i++)
        {
            bones[i].localPosition = pose[i].position;
            bones[i].localRotation = pose[i].rotation;
        }
    }

    static void ExtendArm(Transform[] arm, Vector3 direction)
    {
        // The model binds in an A pose. Rotate each segment around its own pivot
        // without changing the authored bone lengths, shoulder width or hand twist.
        for (int i = 0; i < arm.Length - 1; i++)
        {
            Vector3 segment = arm[i + 1].position - arm[i].position;
            arm[i].rotation = Quaternion.FromToRotation(segment, direction) * arm[i].rotation;
        }
    }

    public void Toggle()
    {
        if (Showing)
        {
            // Also restore cloth bones which have no curves on the idle clip.
            Apply(animated);
            animator.enabled = true;
            animator.Update(0);
            animator.keepAnimatorControllerStateOnDisable = keepState;
        }
        else
        {
            Capture(animated);
            keepState = animator.keepAnimatorControllerStateOnDisable;
            animator.keepAnimatorControllerStateOnDisable = true;
            animator.enabled = false;
            Apply(rest);
            ExtendArm(leftArm, actor.right);
            ExtendArm(rightArm, -actor.right);
            for (int i = 0; i < eyes.Length; i++)
                if (blinkIndices[i] >= 0)
                    eyes[i].SetBlendShapeWeight(blinkIndices[i], openEyes[i]);
        }
        Showing = !Showing;
    }
}
