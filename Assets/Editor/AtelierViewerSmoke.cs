using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Drive the real uGUI buttons. Runs from -executeMethod AtelierViewerSmoke.Run.
[InitializeOnLoad]
public static class AtelierViewerSmoke
{
    const string Key="Silk.Atelier.Check";
    static int stage;
    static float checkAfter;
    static string error;
    static double deadline;
    static readonly string[] Tabs={"","丝袜","光照","环境","内裤","内裤"};
    static readonly string[] Pages={"","Styles","Lighting","Ambience","Briefs panel",""};

    static AtelierViewerSmoke()
    {
        if(SessionState.GetBool(Key,false))Listen();
    }

    public static void Run() => StartTest(false);
    public static void RunShowcase() => StartTest(true);

    static void StartTest(bool showcase)
    {
        SessionState.SetBool(Key+".showcase",showcase);
        SessionState.SetBool(Key+".previous",EditorSettings.enterPlayModeOptionsEnabled);
        EditorSettings.enterPlayModeOptionsEnabled=false;
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        SessionState.SetBool(Key,true);
        Listen();
        EditorApplication.EnterPlaymode();
    }
    static void Listen()
    {
        if (SessionState.GetBool(Key+".showcase",false))
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= AddShowcase;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += AddShowcase;
        }
        deadline=EditorApplication.timeSinceStartup+160;
        EditorApplication.update-=Tick;
        EditorApplication.update+=Tick;
        Application.logMessageReceived-=Observe;
        Application.logMessageReceived+=Observe;
    }

    static void AddShowcase(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (!Application.isPlaying || scene.name != "Main") return;
        var stageRoot = UnityEngine.Object.FindObjectOfType<CameraController>().rotateObject;
        var item = new GameObject("Demo").AddComponent<ShowcaseActor>();
        item.gameObject.SetActive(false);
        item.transform.SetParent(stageRoot, false);
        item.transform.position = stageRoot.Find("keQing2").position;
        item.height = 1.1f;
        var shape = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        shape.transform.SetParent(item.transform, false);
        shape.transform.position = item.transform.position + Vector3.up * .55f;
        shape.transform.localScale = new Vector3(.36f, .55f, .36f);
        shape.GetComponent<Renderer>().material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = Color.cyan };
    }

    static void CheckShowcase(Transform root, Camera view, Canvas canvas)
    {
        bool Active(string path) => root.Find(path).gameObject.activeInHierarchy;
        void Click(string path) => root.Find(path).GetComponent<Button>().onClick.Invoke();
        var viewer = view.GetComponent<CameraController>();
        bool demo = viewer.rotateObject.Find("Demo").gameObject.activeInHierarchy;
        bool original = viewer.rotateObject.Find("keQing2").gameObject.activeInHierarchy;
        switch (stage)
        {
            case 0:
                if (demo || !original) throw new Exception("Incorrect initial actor");
                Click("Navigation/丝袜");
                break;
            case 1:
                if (!Active("Styles")) throw new Exception("Styles not open");
                Click("CharacterRoster/Demo");
                break;
            case 2:
            case 5:
                if (!demo || original || Active("Navigation/丝袜") || Active("Navigation/内裤")
                    || Active("Styles") || Active("Briefs panel") || Active("Actions") || Active("Tools/T Pose")
                    || !Active("Navigation/光照") || !Active("Navigation/环境"))
                    throw new Exception("Showcase controls are not isolated");
                viewer.UndoTear();
                viewer.Repair();
                viewer.CancelPointer();
                viewer.Zoom(Vector2.zero, 1);
                viewer.ResetView();
                if (stage == 2)
                {
                    Capture(view,canvas,100);
                    Click("Navigation/光照");
                }
                else Click("CharacterRoster/Keqing");
                break;
            case 3:
                if (!Active("Lighting")) throw new Exception("Lighting unavailable");
                Click("Navigation/光照");
                Click("CharacterRoster/HuangQuan");
                break;
            case 4:
                if (!Active("CharacterRoster/HuangQuan") || !root.Find("CharacterRoster/HuangQuan").GetComponent<Button>().interactable) return;
                if (demo || original || !Active("Navigation/丝袜") || Active("Navigation/内裤"))
                    throw new Exception("Alternate actor controls failed");
                Click("CharacterRoster/Demo");
                break;
            case 6:
                if (demo || !original || !Active("Navigation/丝袜") || !Active("Navigation/内裤") || !Active("Tools/T Pose"))
                    throw new Exception("Original controls failed to restore");
                Click("Navigation/内裤");
                break;
            case 7:
                if (!Active("Briefs panel")) throw new Exception("Original panel did not reopen");
                Click("CharacterRoster/Demo");
                break;
            case 8:
                if (!demo || Active("Briefs panel")) throw new Exception("Previous panel leaked");
                Debug.Log("SHOWCASE PASS " + Screen.width + "x" + Screen.height);
                Finish(0);
                return;
        }
        stage++;
        checkAfter=Time.unscaledTime+.4f;
    }
    static void Observe(string message,string trace,LogType type)
    {
        if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)error=message+" "+trace;
    }
    static void Tick()
    {
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Stage "+stage);
            if(!EditorApplication.isPlaying||Time.frameCount<12||Time.unscaledTime<checkAfter)return;
            if(error!=null)throw new Exception(error);
            var canvas=GameObject.Find("WardrobeCanvas").GetComponent<Canvas>();
            var root=canvas.transform.Find("Wardrobe");
            var view=UnityEngine.Object.FindObjectOfType<CameraController>().GetComponent<Camera>();
            if (SessionState.GetBool(Key+".showcase", false)) { CheckShowcase(root, view, canvas); return; }
            if(stage%2==0)
            {
                string tab=Tabs[stage/2];
                if(tab!="")root.Find("Navigation/"+tab).GetComponent<Button>().onClick.Invoke();
                checkAfter=Time.unscaledTime+.50f;
                stage++;
                return;
            }
            string page=Pages[stage/2];
            foreach(var id in Pages)
                if(id!=""&&root.Find(id).gameObject.activeSelf!=(id==page))throw new Exception("Wrong state "+id);
            foreach(var label in root.GetComponentsInChildren<Text>())
                foreach(char ch in label.text)
                    if(!char.IsWhiteSpace(ch)&&!label.font.HasCharacter(ch))throw new Exception("Missing character "+ch+" in "+label.text);
            if(page=="Styles")
            {
                root.Find("Styles/过膝").GetComponent<Button>().onClick.Invoke();
                var scroll=root.Find("Styles/Styles viewport").GetComponent<ScrollRect>();
                int count=0;
                foreach(Transform child in scroll.content)if(child.gameObject.activeSelf)count++;
                if(count!=6)throw new Exception("Unexpected filter count "+count);
                root.Find("Styles/全部").GetComponent<Button>().onClick.Invoke();
            }
            Debug.Log("ATELIER "+stage+" "+page+" "+Screen.width+"x"+Screen.height);
            Capture(view,canvas,stage);
            stage++;
            if(stage==Tabs.Length*2)
            {
                Debug.Log("ATELIER ALL PASS");
                Finish(0);
            }
        }
        catch(Exception e){Debug.LogException(e);Finish(1);}
    }
    static void Capture(Camera view,Canvas canvas,int index)
    {
        var active=RenderTexture.active;
        var previous=view.targetTexture;
        var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
        var result=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            view.targetTexture=rt;
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=view;
            canvas.planeDistance=view.nearClipPlane+.02f;
            Canvas.ForceUpdateCanvases();
            view.Render();
            RenderTexture.active=rt;
            result.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            result.Apply();
            File.WriteAllBytes("Logs/atelier-panel-"+index+".png",result.EncodeToPNG());
        }
        finally
        {
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera=null;
            view.targetTexture=previous;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.Destroy(result);
        }
    }
    static void Finish(int code)
    {
        SessionState.SetBool(Key+".showcase",false);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= AddShowcase;
        SessionState.SetBool(Key,false);
        EditorApplication.update-=Tick;
        Application.logMessageReceived-=Observe;
        EditorSettings.enterPlayModeOptionsEnabled=SessionState.GetBool(Key+".previous",true);
        EditorApplication.Exit(code);
    }
}
