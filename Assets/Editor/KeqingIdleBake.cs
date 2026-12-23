using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Bake in character space. Playback needs no IK component or extra per-frame
// allocations, and the interaction solver sees the final animated skeleton.
internal static class KeqingIdleBake
{
    const string Folder = "Assets/AssetsRaw/KeQin/Idle/";
    const int Seconds = 14, Rate = 30, Frames = Seconds*Rate;
    const float Tau = 2*Mathf.PI;

    // Mean-centred anatomical rotation deltas, in degrees, sampled over one cycle.
    sealed class Motion
    {
        readonly Vector3[,] data;
        public Motion(string name)
        {
            var rows = File.ReadAllLines("Tools/keqing-idle/"+name+".csv");
            data = new Vector3[rows.Length-1,6];
            for (int i=1;i<rows.Length;i++)
            {
                var v=rows[i].Split(',').Select(x=>float.Parse(x,CultureInfo.InvariantCulture)).ToArray();
                for (int j=0;j<6;j++) data[i-1,j]=new Vector3(v[3*j],v[3*j+1],v[3*j+2]);
            }
        }

        public Vector3 At(int joint,float phase)
        {
            int n=data.GetLength(0);
            float x=Mathf.Repeat(phase,1)*n;
            int i=Mathf.FloorToInt(x);
            return Vector3.Lerp(data[i%n,joint],data[(i+1)%n,joint],x-i);
        }
    }

    static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
    static float Hold(float t,float a,float b,float c,float d) => Ease(a,b,t)*(1-Ease(c,d,t));
    static float Shift(float t)
    {
        t=Mathf.Repeat(t,Seconds);
        return -1+1.85f*Hold(t,1.1f,3.55f,5.1f,7.15f)+
            1.04f*Hold(t,10.05f,11.77f,12.08f,13.96f);
    }
    static float Lift(float t) => Hold(t,6.25f,7.83f,9.06f,10.62f);
    static float Look(float t) => Hold(t,6.45f,7.65f,8.98f,10.03f);
    static float Glance(float t) => Hold(t,1.54f,2.45f,3.04f,4.69f);
    static float Breath(float t) => Mathf.Sin(Tau*(4*t/Seconds+.082f*Mathf.Sin(Tau*t/Seconds)));
    static float Blink(float t) => 100*(Hold(t,1.47f,1.54f,1.57f,1.69f)+
        Hold(t,5.27f,5.34f,5.36f,5.48f)+Hold(t,9.12f,9.19f,9.22f,9.36f)+
        Hold(t,12.38f,12.45f,12.47f,12.60f));

    sealed class Leg
    {
        readonly Transform thigh,knee,foot;
        readonly Vector3 anchor, bendDirection;
        readonly Quaternion sole;
        readonly Quaternion thighRest,kneeRest,footRest;
        readonly float upper,lower;
        public Leg(Dictionary<string,Transform> bones,string suffix)
        {
            thigh=bones["Thigh"+suffix];
            knee=bones["Knee"+suffix];
            foot=bones["Foot"+suffix];
            anchor=foot.position;
            sole=foot.rotation;
            thighRest=thigh.localRotation;
            kneeRest=knee.localRotation;
            footRest=foot.localRotation;
            upper=Vector3.Distance(thigh.position,knee.position);
            lower=Vector3.Distance(knee.position,anchor);
            // The mesh already has a slight forward knee bend in its bind pose.
            // Preserve that plane to keep the knee from drifting sideways.
            Vector3 axis=(anchor-thigh.position).normalized;
            Vector3 bend=Vector3.ProjectOnPlane(knee.position-thigh.position,axis);
            bendDirection=bend.sqrMagnitude>1e-8f ? bend.normalized : thigh.forward;
        }

        public void Reset()
        {
            thigh.localRotation=thighRest;
            knee.localRotation=kneeRest;
            foot.localRotation=footRest;
        }

        // Only lower the pelvis if a planted ankle would otherwise be out of reach.
        public float Excess()
        {
            Vector3 v=thigh.position-anchor;
            float reach=upper+lower-.0002f;
            return v.y-Mathf.Sqrt(Mathf.Max(0,reach*reach-v.x*v.x-v.z*v.z));
        }

        // FromToRotation snaps very small corrections to identity. Use the
        // half-angle quaternion so a sub-millimetre correction still plants the shoe.
        static Quaternion Align(Vector3 from,Vector3 to)
        {
            from.Normalize();
            to.Normalize();
            float dot=Vector3.Dot(from,to);
            if(dot<-.9999f) return Quaternion.FromToRotation(from,to);
            Vector3 cross=Vector3.Cross(from,to);
            return new Quaternion(cross.x,cross.y,cross.z,1+dot).normalized;
        }

        public void Plant()
        {
            Vector3 v=anchor-thigh.position;
            float d=v.magnitude;
            Vector3 axis=v/d;
            Vector3 pole=Vector3.ProjectOnPlane(bendDirection,axis).normalized;
            float along=(upper*upper-lower*lower+d*d)/(2*d);
            Vector3 target=axis*along+pole*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
            thigh.rotation=Align(knee.position-thigh.position,target)*thigh.rotation;
            knee.rotation=Align(foot.position-knee.position,anchor-knee.position)*knee.rotation;
            foot.rotation=sole;
        }
    }

    [MenuItem("Tools/Keqing/重新烘焙待机", true)]
    static bool CanBake() => System.IO.File.Exists(Folder + "Keqing.prefab");

    [MenuItem("Tools/Keqing/重新烘焙待机")]
    public static void Bake()
    {
        var actor=PrefabUtility.LoadPrefabContents(Folder+"Keqing.prefab");
        try
        {
            actor.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            var body=actor.transform.Find("body").GetComponent<SkinnedMeshRenderer>();
            var bones=body.bones.ToDictionary(b=>b.name);
            var hips=bones["Hips"];
            var home=hips.localPosition;
            var hipsRest=hips.localRotation;
            var left=new Leg(bones,"L");
            var right=new Leg(bones,"R");
            AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder+"SoftIdle.anim").SampleAnimation(actor,0);
            var torsoBase=hips.localRotation;
            left.Reset();
            right.Reset();
            hips.localRotation=hipsRest;
            hips.localPosition=home;
            var rest=bones.ToDictionary(p=>p.Key,p=>p.Value.localRotation);
            var subtle=new Motion("subtle");
            var listen=new Motion("listening");
            var animated=new HashSet<string> { "ThighL","KneeL","FootL","ThighR","KneeR","FootR" };
            void Rotate(string name,float x,float y,float z)
            {
                bones[name].localRotation=rest[name]*Quaternion.Euler(x,y,z);
                animated.Add(name);
            }

            void Arm(string s,float t)
            {
                bool l=s=="L";
                int j=l?0:3;
                float side=l?1:-1, shift=Shift(t-.16f), lift=l?0:Lift(t);
                float phase=3*t/Seconds+.06f*Mathf.Sin(Tau*t/Seconds);
                float other=4*t/Seconds+.18f;
                var arm=bones["Arm"+s];
                var elbow=bones["Elbow"+s];
                var wrist=bones["Hand"+s];
                Rotate("Clavicle"+s,-1.3f*Breath(t-.13f),side*1.4f*shift-3*lift,
                    side*(1.5f*Breath(t-.09f)+1.1f*shift+4*lift));
                var chain=new[]{arm,elbow,wrist};
                for(int k=0;k<3;k++)
                {
                    var b=chain[k];
                    Vector3 delta=.48f*subtle.At(j+k,phase)+.38f*listen.At(j+k,other);
                    delta.x+=k==0 ? 2.7f*side*Shift(t-.23f) : -2.5f*Breath(t-.2f);
                    delta.z+=side*(k==0 ? -2.2f+1.6f*shift : .9f*shift);
                    b.rotation=Quaternion.Euler(delta)*b.rotation;
                    animated.Add(b.name);
                }
                // Let the forearm swing forward instead of hanging straight
                // through the flared skirt. The elbow leads the return arc.
                elbow.rotation=Quaternion.AngleAxis(-9+2*shift*side,Vector3.right)*elbow.rotation;
                if(!l)
                {
                    // Lead with the elbow, then turn the wrist and relax the fingers.
                    float lead=Lift(t+.12f), follow=Lift(t-.09f);
                    float turn=Hold(t,7.68f,8.47f,8.71f,9.61f);
                    Vector3 u=elbow.position-arm.position;
                    Vector3 aim=new Vector3(-.39f,-.87f,.32f+.07f*turn);
                    arm.rotation=Quaternion.FromToRotation(u,Vector3.Slerp(u.normalized,aim.normalized,lead))*arm.rotation;
                    Vector3 v=wrist.position-elbow.position;
                    Vector3 reach=new Vector3(.32f+.12f*turn,.72f+.09f*turn,.71f);
                    elbow.rotation=Quaternion.FromToRotation(v,Vector3.Slerp(v.normalized,reach.normalized,lift))*elbow.rotation;
                    Vector3 fingers=bones["MiddleR"].position-wrist.position;
                    Vector3 point=new Vector3(.37f,.85f,.31f-.26f*turn);
                    wrist.rotation=Quaternion.FromToRotation(fingers,Vector3.Slerp(fingers.normalized,point.normalized,follow))*wrist.rotation;
                    wrist.rotation=Quaternion.AngleAxis((24-35*turn)*follow,point.normalized)*wrist.rotation;
                }
                // Project the knuckles outside the skirt silhouette in actor
                // space. Ease out of this constraint as the hand rises.
                Vector3 hand=bones["Middle"+s].position;
                Vector3 offset=hand-hips.position;
                float radius=Mathf.Sqrt(offset.x*offset.x+.98f*offset.z*offset.z);
                float gap=.281f-radius;
                float push=.5f*(gap+Mathf.Sqrt(gap*gap+.000064f))*(1-Ease(.008f,.15f,offset.y));
                Vector3 away=new Vector3(side*.87f,0,.49f)*push;
                Vector3 lever=hand-arm.position;
                arm.rotation=Quaternion.FromToRotation(lever,lever+away)*arm.rotation;
                int digit=0;
                foreach(string finger in new[]{"Index","Middle","Ring","Little"})
                {
                    float curl=2.8f*Breath(t-.31f-digit*.06f)+2*side*shift;
                    if(!l) curl+=Lift(t-.10f-digit*.025f)*(-7+digit*3+13*Hold(t,8.1f,8.68f,9.15f,10.2f));
                    Rotate(finger+s,0,0,-side*curl);
                    Rotate(finger+"Tip"+s,0,0,-side*curl*.73f);
                    digit++;
                }
                Rotate("Thumb"+s,0,side*lift*10,-side*(2*Breath(t)+5*lift));
            }

            var positions=new Vector3[Frames];
            var rotations=new Dictionary<string,Quaternion[]>();
            for(int i=0;i<Frames;i++)
            {
                float t=i/(float)Rate, shift=Shift(t), breath=Breath(t), look=Look(t), glance=Glance(t);
                foreach(var name in animated) bones[name].localRotation=rest[name];
                hips.localPosition=home+new Vector3(.005f*shift,0,.0005f*look);
                Rotate("Hips",.12f*breath,-.55f*shift,.16f*shift);
                hips.position-=Vector3.up*Mathf.Max(0,Mathf.Max(left.Excess(),right.Excess()));
                left.Plant();
                right.Plant();
                // Carry the original torso gesture above the hips. The old
                // pelvis roll pulled the weighted upper thigh into the movement.
                var torso=torsoBase*Quaternion.Euler(.9f*breath,-4*(shift+1),3.65f*(shift+1));
                Rotate("Spine",-1.1f*breath+1.4f*look,2*(shift+1)-3*look,-2.7f*(shift+1));
                bones["Spine"].localRotation=Quaternion.Inverse(hips.localRotation)*torso*bones["Spine"].localRotation;
                Rotate("Chest",-1.4f*Breath(t-.1f),2*glance-4*look,-1.9f*shift-2);
                Rotate("Neck",5*look-.5f*breath,-3+5*glance-6*look,-2+1.8f*shift);
                bones["Head"].rotation=Quaternion.Euler(2+20*look-2*glance+.8f*breath,
                    2+17*glance-20*look+2*shift,-2+4*glance+7*look+1.2f*breath);
                animated.Add("Head");
                Arm("L",t);
                Arm("R",t);
                foreach(string s in new[]{"L","R"})
                {
                    float sign=s=="L"?1:-1;
                    float lag=Look(t-.19f)-look;
                    Rotate("Tail"+s,-10*look+11*lag+.9f*Breath(t-.28f),4*lag,
                        sign*1.4f*Breath(t-.38f)+2*(Shift(t-.27f)-shift));
                    Rotate("Tip"+s,5*lag+.8f*Breath(t-.48f),0,sign*1.2f*Breath(t-.58f));
                }
                positions[i]=hips.localPosition;
                foreach(string name in animated)
                {
                    if(!rotations.TryGetValue(name,out var samples))
                        rotations.Add(name,samples=new Quaternion[Frames]);
                    var q=bones[name].localRotation;
                    if(i>0 && Quaternion.Dot(samples[i-1],q)<0) q=new Quaternion(-q.x,-q.y,-q.z,-q.w);
                    samples[i]=q;
                }
            }

            var clip=new AnimationClip { name="AttentiveIdle",frameRate=Rate,wrapMode=WrapMode.Loop };
            void Curve(string path,Type type,string property,Func<int,float> value)
            {
                var keys=new Keyframe[Frames+1];
                for(int i=0;i<=Frames;i++)
                {
                    float slope=(value((i+1)%Frames)-value((i+Frames-1)%Frames))*Rate*.5f;
                    keys[i]=new Keyframe(i/(float)Rate,value(i%Frames),slope,slope);
                }
                if(keys.All(k=>Mathf.Abs(k.value-keys[0].value)<1e-7f))
                    keys=new[]{keys[0],keys[Frames]};
                clip.SetCurve(path,type,property,new AnimationCurve(keys));
            }
            string PathOf(string name)=>AnimationUtility.CalculateTransformPath(bones[name],actor.transform);
            for(int k=0;k<3;k++)
                Curve(PathOf("Hips"),typeof(Transform),"localPosition."+"xyz"[k],i=>positions[i][k]);
            foreach(var pair in rotations)
                for(int k=0;k<4;k++)
                    Curve(PathOf(pair.Key),typeof(Transform),"localRotation."+"xyzw"[k],i=>pair.Value[i][k]);
            foreach(string path in new[]{"face","hair"})
                Curve(path,typeof(SkinnedMeshRenderer),"blendShape.Blink",i=>Blink(i/(float)Rate));
            var settings=AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime=true;
            settings.stopTime=Seconds;
            AnimationUtility.SetAnimationClipSettings(clip,settings);
            var existing=AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder+"AttentiveIdle.anim");
            if(existing)
            {
                EditorUtility.CopySerialized(clip,existing);
                UnityEngine.Object.DestroyImmediate(clip);
                clip=existing;
            }
            else AssetDatabase.CreateAsset(clip,Folder+"AttentiveIdle.anim");
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder+"Keqing.controller");
            var state=controller.layers[0].stateMachine.defaultState;
            state.motion=clip;
            EditorUtility.SetDirty(state);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(clip);
            AssetDatabase.SaveAssetIfDirty(controller);
        }
        finally { PrefabUtility.UnloadPrefabContents(actor); }
    }
}
