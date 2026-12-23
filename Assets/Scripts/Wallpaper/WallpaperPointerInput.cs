using System;
using System.IO;
using System.Threading;
using UnityEngine;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.IO.MemoryMappedFiles;
#endif

// The native host writes only desktop-local interaction events to a private
// memory mapping. The normal Unity Input System remains untouched.
internal sealed class WallpaperPointerInput : IDisposable
{
    const int Unit = 1000000, Slots = 512, Header = 64, Record = 20;
    internal const int Move=1, Down=2, Up=3, Wheel=4, Cancel=5, Leave=6;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    MemoryMappedFile map;
    MemoryMappedViewAccessor memory;
    int lastRead, regionSequence;
    float nextPublish;
    Transform cachedActor;
    Renderer[] renderers;
#endif
    internal WallpaperPointerInput(string directory)
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        try
        {
            string path = Path.Combine(directory, "pointer-map.txt");
            if (!File.Exists(path)) return;
            string name = File.ReadAllText(path).Trim();
            if (!name.StartsWith(@"Local\Silk.Pointer.", StringComparison.Ordinal)) return;
            map = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.ReadWrite);
            memory = map.CreateViewAccessor();
            lastRead = memory.ReadInt32(0);
            regionSequence = memory.ReadInt32(8) & ~1;
            Invalidate();
            Debug.Log("Wallpaper desktop pointer bridge connected.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Wallpaper desktop pointer unavailable: " + ex.Message);
            Dispose();
        }
#endif
    }
    internal void Invalidate()
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        if(memory==null)return;
        WriteRegion(false,0,0,0,0);
        lastRead=memory.ReadInt32(0);
        nextPublish=0f;
#endif
    }
    internal void Publish(Transform actor, Camera camera)
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        if(memory==null)return;
        if(Time.realtimeSinceStartup<nextPublish&&actor==cachedActor)return;
        nextPublish=Time.realtimeSinceStartup+.08f;
        if(actor!=cachedActor||renderers==null)
        {
            cachedActor=actor;
            renderers=actor?actor.GetComponentsInChildren<Renderer>(true):null;
        }
        if(!actor||!camera||renderers==null||Screen.width<=0||Screen.height<=0)
        {
            WriteRegion(false,0,0,0,0);
            return;
        }
        float minX=float.PositiveInfinity,minY=float.PositiveInfinity;
        float maxX=float.NegativeInfinity,maxY=float.NegativeInfinity;
        foreach(var renderer in renderers)
        {
            if(!renderer||!renderer.enabled||!renderer.gameObject.activeInHierarchy||
                renderer is ParticleSystemRenderer||renderer is TrailRenderer||renderer is LineRenderer)continue;
            Bounds b=renderer.bounds;
            if(b.extents.sqrMagnitude<1e-8f||b.extents.sqrMagnitude>100f)continue;
            Vector3 c=b.center,e=b.extents;
            for(int i=0;i<8;i++)
            {
                Vector3 p=c+new Vector3((i&1)==0?-e.x:e.x,(i&2)==0?-e.y:e.y,(i&4)==0?-e.z:e.z);
                Vector3 q=camera.WorldToScreenPoint(p);
                if(q.z<=camera.nearClipPlane)continue;
                minX=Mathf.Min(minX,q.x);maxX=Mathf.Max(maxX,q.x);
                minY=Mathf.Min(minY,q.y);maxY=Mathf.Max(maxY,q.y);
            }
        }
        if(float.IsInfinity(minX)||maxX<0||minX>Screen.width||maxY<0||minY>Screen.height)
        {
            WriteRegion(false,0,0,0,0);
            return;
        }
        const float padding=14f;
        int left=Mathf.RoundToInt(Mathf.Clamp01((minX-padding)/Screen.width)*Unit);
        int right=Mathf.RoundToInt(Mathf.Clamp01((maxX+padding)/Screen.width)*Unit);
        int top=Mathf.RoundToInt(Mathf.Clamp01(1f-(maxY+padding)/Screen.height)*Unit);
        int bottom=Mathf.RoundToInt(Mathf.Clamp01(1f-(minY-padding)/Screen.height)*Unit);
        WriteRegion(right>left&&bottom>top,left,top,right,bottom);
#endif
    }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    void WriteRegion(bool valid,int left,int top,int right,int bottom)
    {
        int n=regionSequence+2;
        memory.Write(8,n-1);
        Thread.MemoryBarrier();
        memory.Write(12,valid?1:0);
        memory.Write(16,Environment.TickCount);
        memory.Write(20,left);memory.Write(24,top);
        memory.Write(28,right);memory.Write(32,bottom);
        Thread.MemoryBarrier();
        memory.Write(8,n);
        regionSequence=n;
    }
#endif
    internal void Dispatch(CameraController controller)
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        if(memory==null)return;
        int end=memory.ReadInt32(0);
        if(end<lastRead||end-lastRead>Slots)
        {
            lastRead=end;
            controller.ReceiveWallpaperPointer(Cancel,Vector2.zero,0);
            return;
        }
        // Preserve press/release/wheel edges even when several arrive in one frame.
        while(lastRead<end)
        {
            int n=lastRead+1,p=Header+((n-1)%Slots)*Record;
            if(memory.ReadInt32(p)!=n)
            {
                lastRead=end;
                controller.ReceiveWallpaperPointer(Cancel,Vector2.zero,0);
                return;
            }
            int type=memory.ReadInt32(p+4),x=memory.ReadInt32(p+8),y=memory.ReadInt32(p+12),value=memory.ReadInt32(p+16);
            Thread.MemoryBarrier();
            if(memory.ReadInt32(p)!=n)
            {
                lastRead=end;
                controller.ReceiveWallpaperPointer(Cancel,Vector2.zero,0);
                return;
            }
            lastRead=n;
            Vector2 pixel=new Vector2(x/(float)Unit*Screen.width,(1f-y/(float)Unit)*Screen.height);
            controller.ReceiveWallpaperPointer(type,pixel,value);
        }
#endif
    }
    public void Dispose()
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        if(memory!=null){try{Invalidate();}catch{}memory.Dispose();memory=null;}
        if(map!=null){map.Dispose();map=null;}
#endif
    }
}
