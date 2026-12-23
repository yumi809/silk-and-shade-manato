using UnityEngine;
using UnityEngine.UI;

// The style filter row has two widths: a compact pair while the "original
// outfit" button is on stage, and a wide pair when it is hidden. Keeping the
// numbers here makes it impossible for one sheet to grow over the other.
public static class HosieryFilterBar
{
    public const float OriginalX = 268, OriginalWidth = 136, PanelWidth = 422;

    // x of the all / thigh-high tabs, tab width, tab height.
    public static Vector4 Tabs(bool compact) => compact
        ? new Vector4(18, 143, 118, 34)
        : new Vector4(18, 215, 189, 34);

    public static bool Fits(Vector4 tabs, bool originalVisible) => !originalVisible ||
        Mathf.Max(tabs.x + tabs.z, tabs.y + tabs.z) <= OriginalX &&
        OriginalX + OriginalWidth <= PanelWidth;
}

internal sealed partial class WardrobePanel
{
    RectTransform[] sheets;
    RectTransform openSheet, identity, brand, gesturing, backdrop, dockGlass, navGlass;
    Text roman, character, glossValue;
    Image sigil, nameAccent, wordmark;
    const int TabCount = 6;
    readonly Text[] navText = new Text[TabCount];
    readonly Image[] tabIcons = new Image[TabCount], chevrons = new Image[TabCount], medallions = new Image[TabCount];
    bool portraitMode;
    float margin, safeTop;
    const float DockHeight = 61, BottomSpace = 102;

    static void Frame(RectTransform rect,float x,float y,float width,float height)
    {
        rect.anchoredPosition=new Vector2(x,-y);
        rect.sizeDelta=new Vector2(width,height);
    }

    static RectTransform Stretch(RectTransform rect,float inset=0)
    {
        rect.anchorMin=Vector2.zero;
        rect.anchorMax=Vector2.one;
        rect.offsetMin=Vector2.one*inset;
        rect.offsetMax=-Vector2.one*inset;
        return rect;
    }

    internal static Image Ring(Transform parent,string name,float x,float y,float w,float h,Color tint)
    {
        var edge=Fill(Box(parent,name,x,y,w,h),tint);
        ((AtelierShape)edge).Shape(999,1.4f);
        edge.raycastTarget=false;
        return edge;
    }

    internal static RectTransform GlassCard(RectTransform rect,bool panel=false)
    {
        var face=Fill(rect,panel?PanelPaper:Ink);
        ((AtelierShape)face).Shape(panel?20:999,0,true);
        var border=Fill(Stretch(Box(rect,"Edge",0,0,0,0)),new Color32(255,255,255,34));
        ((AtelierShape)border).Shape(panel?20:999,1.05f);
        border.raycastTarget=false;
        return rect;
    }

    internal static Image Star(Transform parent,float x,float y,float size,Color tint) =>
        Icon(parent,Glyph.Spark,x,y,size,tint);

    void BuildStage()
    {
        backdrop=Box(root,"Stage vignette",0,0,0,0);
        backdrop.gameObject.AddComponent<AtelierShade>().raycastTarget=false;
        brand=Box(root,"Signature",0,0,264,54);
        // No upstream branding in this build: the emblem only carries the tint.
        wordmark=Icon(brand,Glyph.Emblem,0,3,46,Accent);
        wordmark.enabled=false;
        identity=Box(root,"Identity",0,0,310,120);
        character=Label(Box(identity,"Actor",0,0,302,75),"",54,TextAnchor.MiddleLeft);
        roman=Label(Box(identity,"Roman",39,76,260,25),"",15,TextAnchor.MiddleLeft);
        nameAccent=Fill(Box(identity,"Underline",2,87,23,2),Accent,false);
        nameAccent.raycastTarget=false;
        sigil=Icon(identity,Glyph.Spark,20,81,14,Accent);
        identity.gameObject.AddComponent<WardrobeReveal>();
        // The name of whoever is about to appear, not of the upstream heroine.
        SetIdentity(camera.GetComponent<CameraController>().HasDefaultActor ? "Keqing" : CameraController.FirstCharacter() ?? "");
        BuildLanguageSwitch();
        gesturing=Box(root,"Pointer guide",0,0,330,38);
        Icon(gesturing,Glyph.Cursor,0,8,21,Muted);
        Label(Box(gesturing,"Guide",30,0,280,38),MobileQuality.On?"拖动旋转     /     双指缩放":"拖动旋转     /     滚轮缩放",16,TextAnchor.MiddleLeft).color=Muted;
    }

    string identityId;

    // EN / RU pill next to the signature. English is the default.
    // Portrait hides the signature, so the pill moves to the corner there.
    RectTransform languagePill;
    void PlaceLanguageSwitch()
    {
        languagePill.SetParent(portraitMode?root:brand,false);
        languagePill.localScale=Vector3.one*(portraitMode?1.3f:1);
        languagePill.anchoredPosition=portraitMode?new Vector2(17,-28):new Vector2(0,-10);
    }

    void BuildLanguageSwitch()
    {
        var pill=languagePill=GlassCard(Box(brand,"Language",0,10,86,34));
        var text=Label(Box(pill,"Label",0,0,86,34),"",15);
        text.supportRichText=true;
        string Caption()=>Loc.Current==Loc.Lang.En
            ? "<b>EN</b>  <color=#77736f>RU</color>"
            : "<color=#77736f>EN</color>  <b>RU</b>";
        text.text=Caption();
        var button=AddButton(pill.GetComponent<Image>(),Loc.Toggle);
        ToolHint(button,()=>Loc.Current==Loc.Lang.En?"Русский язык":"English");
        Loc.Changed+=()=>
        {
            if(!text) return;
            text.text=Caption();
            if(identityId!=null) SetIdentity(identityId);
        };
    }

    void SetIdentity(string id)
    {
        identityId=id;
        string latin;
        Color tint=CharacterRosterPanel.Theme(id);
        switch(id)
        {
            case "YaeMiko": latin="Y A E   M I K O";break;
            case "HuangQuan": latin="A C H E R O N";break;
            case "JinLiu": latin="J I N G L I U";break;
            case "Manato": latin="K O M A N O   M A N A T O";break;
            case "Itto": latin="A R A T A K I   I T T O";break;
            case "Alhaitham": latin="A L - H A I T H A M";break;
            case "Childe": latin="T A R T A G L I A";break;
            case "Keqing": latin="K E Q I N G";break;
            case "": latin=Loc.T("请先准备模型");break;   // nothing baked yet
            default: latin=string.Join(" ",id.ToUpperInvariant().ToCharArray());break;
        }
        character.text=exhibit ? exhibit.Label : id=="" ? Loc.T("没有模型") : CharacterRosterPanel.Name(id);
        roman.text=latin;
        sigil.color=nameAccent.color=roman.color=wordmark.color=tint;
        if(identity.gameObject.activeInHierarchy) identity.GetComponent<WardrobeReveal>().Show(true,false);
        if(poseIcon) poseIcon.sprite=glyphs[(int)(Paused ? Glyph.Play : alternate || exhibit ? Glyph.Pause : Glyph.Pose)];
    }

    void BuildNavigation()
    {
        navGlass=GlassCard(Box(navigation,"Collapsed rail",0,0,0,0));
        string[] keys={"丝袜","内裤","光照","环境","姿势","玩耍"};
        string[] captions={"丝袜","内装","光照","环境","姿势","玩耍"};
        Glyph[] icons={Glyph.Stocking,Glyph.Hanger,Glyph.Sun,Glyph.Wind,Glyph.Pose,Glyph.Hanger};
        for(int i=0;i<tabs.Length;i++)
        {
            var sheet=sheets[i];
            sheet.gameObject.SetActive(false);
            var tab=tabs[i]=ButtonAt(navigation,keys[i],0,0,170,54,()=>TogglePanel(sheet),false);
            ((AtelierShape)tab.image).Shape(999);
            tab.image.color=Color.clear;
            var hover=Fill(Stretch(Box(tab.transform,"Hover",0,0,0,0)),new Color32(255,255,255,20));
            ((AtelierShape)hover).Shape(999);
            hover.raycastTarget=false;
            ((ViewerHintButton)tab).BindHighlight(hover);
            var medallion=medallions[i]=Dot(Box(tab.transform,"Medallion",3,3,40,40),new Color32(0,0,0,0));
            medallion.raycastTarget=false;
            Ring(medallion.transform,"Edge",0,0,40,40,new Color32(255,255,255,46));
            tabIcons[i]=Icon(tab.transform,icons[i],0,0,26,Paper);
            navText[i]=Label(Box(tab.transform,"Caption",53,0,80,54),captions[i],20,TextAnchor.MiddleLeft);
            chevrons[i]=Icon(tab.transform,Glyph.Chevron,121,16,14,new Color32(245,235,255,145));
        }
    }

    void LayoutNavigation(float width,float height)
    {
        bool rail=openSheet && !portraitMode;
        int count=0;
        foreach (var tab in tabs) if (tab.gameObject.activeSelf) count++;
        float h=count*55+7;
        float groupHeight=h+136;
        float top=Mathf.Max(safeTop, (height-groupHeight)*.47f);
        brand.gameObject.SetActive(!portraitMode);
        brand.anchoredPosition=new Vector2(margin,-28);
        PlaceLanguageSwitch();
        bool showIdentity=!rail && !portraitMode;
        bool reappear=showIdentity&&!identity.gameObject.activeSelf;
        identity.gameObject.SetActive(showIdentity);
        identity.anchoredPosition=new Vector2(margin+6,-top);
        if(reappear) identity.GetComponent<WardrobeReveal>().Show(true,false);
        float dockW=Mathf.Min(width-34,count*101+18);
        if(portraitMode)
            Frame(navigation,(width-dockW)*.5f,height-94,dockW,76);
        else if(rail)
            Frame(navigation,margin,(height-h)*.5f,60,h);
        else
            Frame(navigation,margin+3,top+130,146,h);
        navGlass.gameObject.SetActive(rail || portraitMode);
        navGlass.sizeDelta=navigation.sizeDelta;
        int k=0;
        for(int i=0;i<tabs.Length;i++)
        {
            var tab=tabs[i];
            if(!tab.gameObject.activeSelf)continue;
            var rect=tab.image.rectTransform;
            if(portraitMode)
            {
                float step=(dockW-16)/count;
                Frame(rect,8+step*k,6,step-1,64);
                Frame(tabIcons[i].rectTransform,(step-26)*.5f,6,25,25);
                Frame(navText[i].rectTransform,0,32,step-1,26);
                navText[i].fontSize=16;
                navText[i].alignment=TextAnchor.MiddleCenter;
            }
            else
            {
                Frame(rect,rail?7:0,8+k*55,rail?46:146,46);
                Frame(tabIcons[i].rectTransform,12,12,22,22);
                Frame(navText[i].rectTransform,60,0,74,46);
                navText[i].fontSize=18;
                navText[i].alignment=TextAnchor.MiddleLeft;
            }
            navText[i].color=openSheet==sheets[i]?ActiveIcon:Paper;
            navText[i].gameObject.SetActive(!rail);
            chevrons[i].gameObject.SetActive(!rail&&!portraitMode);
            medallions[i].gameObject.SetActive(!rail&&!portraitMode);
            k++;
        }
    }

    void Layout()
    {
        if(layoutWidth!=Screen.width||layoutHeight!=Screen.height)windowPosition=null;
        layoutWidth=Screen.width;
        layoutHeight=Screen.height;
        float pixels=layoutWidth<layoutHeight
            ? Mathf.Min(layoutWidth/464f,layoutHeight/735f)
            : MobileQuality.On   // a phone on its side: as large as fits, for fingers
                ? Mathf.Min(layoutHeight/544f,layoutWidth/1050f)
                : Mathf.Min(Mathf.Clamp(layoutHeight/900f,.70f,1.5f),layoutHeight/544f,layoutWidth/1320f);
        pixels=Mathf.Max(.1f,pixels);
        if(tooltip)tooltip.gameObject.SetActive(false);
        controls.scaleFactor=pixels;
        float w=layoutWidth/pixels,h=layoutHeight/pixels;
        portraitMode=w<1030;
        margin=Mathf.Clamp(w*.034f,28,68);
        safeTop=h<680?84:110;
        Frame(backdrop,0,0,w,h);
        backdrop.GetComponent<AtelierShade>().SetCompact(portraitMode);
        LayoutNavigation(w,h);
        LayoutGrid(h);
        foreach(var sheet in sheets)PositionSheet(sheet);
        PlaceTools(w,h);
        roster.Layout(w,portraitMode,h);
#if UNITY_EDITOR
        LayoutEditorCreator(w);
#endif
        gesturing.anchoredPosition=portraitMode?new Vector2((w-300)*.5f,142-h):new Vector2(margin+7,84-h);
        bottom.anchoredPosition=portraitMode?new Vector2(17,-safeTop):new Vector2(margin,90-h);
        hint.rectTransform.anchoredPosition=new Vector2(0,portraitMode?-52:48);
        ((RectTransform)notice.transform.parent).anchoredPosition=new Vector2((w-244)*.5f,170-h);
    }

    void LayoutGrid(float height)
    {
        int columns=portraitMode?4:3;
        float cardW=(StyleListWidth+10)/columns-10;
        float stride=portraitMode?91:110;
        var styles=interaction.wardrobe.styles;
        int count=0;
        for(int i=0;i<frames.Length;i++)
        {
            bool show=!thighHighOnly||styles[i].HasHem;
            var tile=frames[i].rectTransform;
            tile.gameObject.SetActive(show);
            if(!show)continue;
            Frame(tile,(count%columns)*(cardW+10),count/columns*stride,cardW,stride-10);
            float previewH=stride-46;
            var preview=tile.Find("Preview").GetComponent<RawImage>();
            Frame(preview.rectTransform,4,4,cardW-8,previewH);
            if(preview.texture)
            {
                float ratio=(cardW-8)*preview.texture.height/(previewH*preview.texture.width);
                float x=Mathf.Min(1,ratio),y=Mathf.Min(1,1/ratio);
                preview.uvRect=new Rect((1-x)/2,(1-y)/2,x,y);
            }
            var caption=tile.Find("Name").GetComponent<Text>();
            Frame(caption.rectTransform,3,previewH+4,cardW-6,31);
            caption.resizeTextForBestFit=true;
            caption.resizeTextMinSize=12;
            caption.fontSize=caption.resizeTextMaxSize=portraitMode?15:17;
            count++;
        }
        float gridHeight=Mathf.CeilToInt(count/(float)columns)*stride-10;
        float space=height-safeTop-BottomSpace-StyleListTop-72;
        if(portraitMode)space=Mathf.Min(height*.27f,2.6f*stride);
        float listHeight=Mathf.Clamp(gridHeight,96,Mathf.Min(space,4.35f*stride));
        float range=styleContent.rect.height-styleViewport.rect.height;
        float progress=range>0?Mathf.Clamp01(styleContent.anchoredPosition.y/range):0;
        styleScroll.StopMovement();
        styleViewport.sizeDelta=new Vector2(StyleListWidth,listHeight);
        styleContent.sizeDelta=new Vector2(StyleListWidth,Mathf.Max(gridHeight,listHeight));
        styleContent.anchoredPosition=new Vector2(0,progress*Mathf.Max(0,gridHeight-listHeight));
        styleScrollRail.sizeDelta=new Vector2(3,listHeight);
        float footer=StyleListTop+listHeight+10;
        panel.sizeDelta=new Vector2(WindowWidth,footer+58);
        glossLabel.anchoredPosition=new Vector2(21,-footer);
        slider.GetComponent<RectTransform>().anchoredPosition=new Vector2(86,-footer);
        Select(allStyles,!thighHighOnly);
        Select(thighStyles,thighHighOnly);
        bool originalVisible = originalStyle.gameObject.activeSelf;
        Vector4 tabs = HosieryFilterBar.Tabs(alternate || originalVisible);
        Frame(allStyles.image.rectTransform,tabs.x,80,tabs.z,tabs.w);
        Frame(thighStyles.image.rectTransform,tabs.y,80,tabs.z,tabs.w);
        allStyles.GetComponentInChildren<Text>(true).rectTransform.sizeDelta=new Vector2(tabs.z,tabs.w);
        thighStyles.GetComponentInChildren<Text>(true).rectTransform.sizeDelta=new Vector2(tabs.z,tabs.w);
        UpdateStyleScrollHint();
    }

    void PositionSheet(RectTransform sheet)
    {
        var view=new Vector2(layoutWidth,layoutHeight)/controls.scaleFactor;
        Vector2 home=portraitMode?new Vector2((view.x-WindowWidth)/2,sheet.rect.height+112-view.y)
                                 :new Vector2(margin+84,(sheet.rect.height-view.y)*.5f);
        sheet.anchoredPosition=ClampWindow(sheet,windowPosition??home);
    }

    void MoveWindow(RectTransform sheet,Vector2 position)
    {
        sheet.anchoredPosition=ClampWindow(sheet,position);
        windowPosition=sheet.anchoredPosition;
    }

    Vector2 ClampWindow(RectTransform sheet,Vector2 position)
    {
        var view=new Vector2(layoutWidth,layoutHeight)/controls.scaleFactor;
        float x=Mathf.Clamp(position.x,portraitMode?8:margin+80,view.x-WindowWidth-8);
        float limit=view.y-sheet.rect.height-(portraitMode?106:BottomSpace);
        return new Vector2(x,-Mathf.Clamp(-position.y,Mathf.Min(safeTop,limit),limit));
    }

    void PlaceTools(float width,float height)
    {
        float length=hidden?ToolSize:(HasPose?3:2)*ToolStep+ToolSize+18;
        bool aboveDrawer=portraitMode && !hidden && openSheet &&
            height-openSheet.rect.height-124-length < safeTop;
        bool vertical=portraitMode&&!hidden&&!aboveDrawer;
        float w=hidden?ToolSize:vertical?DockHeight:length;
        float h=hidden?ToolSize:vertical?length:DockHeight;
        float top=vertical?Mathf.Min(height*.35f, height-120-h):height-h-30;
        if (aboveDrawer) top=safeTop;
        if(vertical&&openSheet) top=Mathf.Max(safeTop,Mathf.Min(top,height-124-openSheet.rect.height-h));
        // A short portrait screen shares the right edge with the web controls.
        float x = aboveDrawer ? 14 : width-w-(portraitMode?14:margin);
        Frame(tools,x,top,w,h);
        dockGlass.gameObject.SetActive(!hidden);
        dockGlass.sizeDelta=tools.sizeDelta;
        for(int i=0;i<4;i++)
        {
            var b=i==0?poseButton:i==1?resetView:i==2?takePhoto:visibility;
            int slot=HasPose?i:i-1;
            b.image.rectTransform.anchoredPosition=hidden?Vector2.zero:
                new Vector2(vertical?9:9+slot*ToolStep,vertical?-9-slot*ToolStep:-9);
        }
        visibility.image.color=hidden?Ink:Color.clear;
    }
}
