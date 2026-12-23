using System;
using UnityEngine;
using UnityEngine.UI;

internal sealed partial class WardrobePanel : IDisposable
{
#if UNITY_EDITOR
    // Optional editor panel. Calls are omitted when the extension is absent.
    partial void BuildEditorCreator();
    partial void LayoutEditorCreator(float width);
    partial void TickEditorCreator();
    partial void DisposeEditorCreator();
#endif

    readonly Camera camera;
    readonly StockingInteraction interaction;
    readonly Canvas original, controls;
    readonly GameObject oldLighting;
    readonly RectTransform root, panel, briefs, lighting, ambience, poses, play, tools, bottom, glossLabel;
    Button[] poseButtons, faceButtons;
    Button followButton;
    ActorLife Living => alternate ? alternate.GetComponent<ActorLife>() : null;
    ActorPoses Posing => alternate ? alternate.GetComponent<ActorPoses>() : null;
    readonly RectTransform styleViewport, styleContent, styleScrollRail, styleScrollThumb;
    readonly ScrollRect styleScroll;
    readonly Button allStyles, thighStyles, originalStyle;
    readonly RectTransform navigation, windRow;
    readonly CharacterRosterPanel roster;
    StarRailWardrobeActor alternate;
    ShowcaseActor exhibit;
    bool HasPose => !exhibit || exhibit.CanPause;
    bool Paused => exhibit ? !exhibit.Playing : alternate ? !alternate.Idle : interaction.ShowingTPose;
    readonly Button undo, repair, unpin, poseButton, resetView, takePhoto, visibility;
    readonly RectTransform tooltip;
    readonly Image visibilityIcon, poseIcon;
    RectTransform hintAnchor;
    readonly Button[] tabs = new Button[TabCount];
    readonly Button[] pins = new Button[4];
    readonly Image[] frames;
    readonly Text hint, title, notice, tooltipText;
    readonly Slider slider;
    readonly ViewerScreenshot screenshot;
    float noticeUntil;
    Vector2? windowPosition;
    int layoutWidth, layoutHeight;
    bool hidden, displayedTPose, thighHighOnly;
    const float WindowWidth = 422, StyleListTop = 126, StyleListWidth = 386;
    const float ToolSize = 43, ToolStep = 51;
    const int RailRadius = 2;
    // Smoky mauve glass, warm ivory type, rosewood and champagne accents.
    static readonly Color Ink = new Color32(40, 27, 36, 196);
    static readonly Color Surface = new Color32(84, 58, 72, 150);
    static readonly Color RailColor = new Color32(255, 228, 214, 84);
    static readonly Color ActiveSurface = new Color32(176, 84, 86, 226);
    static readonly Color Accent = new Color32(244, 196, 160, 255);
    static readonly Color Paper = new Color32(255, 248, 241, 255);
    static readonly Color ActiveIcon = new Color32(255, 236, 214, 255);
    static readonly Color Muted = new Color32(222, 204, 202, 255);
    static readonly Color PanelPaper = new Color32(44, 29, 39, 226);
    static readonly Color TextInk = Paper;

    static Material glass;
    static Font uiFont;

    internal static RectTransform Box(Transform parent, string name, float x, float y, float w, float h)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    internal static Image Fill(RectTransform rect, Color color, bool round = true)
    {
        Image image = round ? rect.gameObject.AddComponent<AtelierShape>() : rect.gameObject.AddComponent<Image>();
        if (round) image.material = glass;
        image.color = color;
        return image;
    }

    static void State(Image image, bool selected, Color normal)
    {
        image.color = selected ? ActiveSurface : normal;
        if (image is AtelierShape shape) shape.Select(selected);
    }

    internal static Text Label(RectTransform rect, string value, int size = 19, TextAnchor align = TextAnchor.MiddleCenter)
    {
        var label = rect.gameObject.AddComponent<Text>();
        label.font = uiFont;
        label.fontSize = size;
        if (Loc.Known(value))
        {
            // Translated captions can be longer than the original Chinese.
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Max(9, size - 8);
            label.resizeTextMaxSize = size;
            Loc.Bind(label, () => Loc.T(value));
        }
        else label.text = value;
        label.alignment = align;
        label.color = TextInk;
        label.raycastTarget = false;
        return label;
    }

    internal static Button AddButton(Image image, Action click)
    {
        var button = image.gameObject.AddComponent<ViewerHintButton>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => click());
        return button;
    }

    static Button ButtonAt(Transform parent, string name, float x, float y, float w, float h, Action click, bool showLabel = true)
    {
        var rect = Box(parent, name, x, y, w, h);
        var button = AddButton(Fill(rect, Surface), click);
        if (showLabel)
            Label(Box(rect, "Label", 0, 0, w, h), name);
        return button;
    }

    static void Select(Button button, bool selected)
    {
        State(button.image, selected, Surface);
        var label = button.GetComponentInChildren<Text>(true);
        if (label) label.color = selected ? ActiveIcon : Muted;
    }

    internal static Image Dot(RectTransform rect, Color color)
    {
        var dot = (AtelierShape)Fill(rect, color);
        dot.Shape(999);
        return dot;
    }


    // Ordered to match Tools/bake-atelier-icons.py.
    enum Glyph
    {
        Stocking, Hanger, Sun, Wind, Reset, Camera, Eye, EyeOff, Close, Grip,
        Pose, Play, Undo, Repair, Unpin, Volume, Muted, WindOff, Bloom, Outline,
        RimLight, Lock, Unlock, Chevron, Check, Spark, Emblem, Cursor, Pause
    }
    static Sprite[] glyphs;

    static Image Icon(Transform parent, Glyph glyph, float x, float y, float size, Color color)
    {
        if (glyphs == null || !glyphs[0])
        {
            var texture = Resources.Load<Texture2D>("Stockings/AtelierGlyphs");
            const int columns = 8;
            int edge = texture.width / columns;
            glyphs = new Sprite[(int)Glyph.Pause + 1];
            for (int i = 0; i < glyphs.Length; i++)
            {
                int cellX = (i % columns) * edge, cellY = texture.height - (i / columns + 1) * edge;
                glyphs[i] = Sprite.Create(texture, new Rect(cellX, cellY, edge, edge), Vector2.one * .5f);
            }
        }
        var image = Fill(Box(parent, "Icon", x, y, size, size), color, false);
        image.sprite = glyphs[(int)glyph];
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    internal static void Plate(RectTransform rect, bool panel = false)
    {
        ((AtelierShape)Fill(rect, panel ? PanelPaper : Ink)).Shape(13, 0, true);
    }

    internal static void Rule(Transform parent, float x, float y, float length, Color tint)
    {
        Fill(Box(parent, "Line", x, y, length, 1.5f), tint, false).raycastTarget = false;
    }

    internal static Image Diamond(Transform parent, float x, float y, float size, Color tint)
    {
        var jewel = Box(parent, "Diamond", x, y, size, size);
        jewel.pivot = Vector2.one * .5f;
        jewel.localRotation = Quaternion.Euler(0, 0, 45);
        var image = Fill(jewel, tint, false);
        image.raycastTarget = false;
        return image;
    }

    static Button Orb(Transform parent, string name, Glyph glyph, float x, float y, float size, Action apply, bool accent = false)
    {
        bool docked = parent.name == "Tools";
        var disc = Dot(Box(parent, name, x, y, size, size), accent ? ActiveSurface : docked ? Color.clear : Ink);
        ((AtelierShape)disc).Shape(999, 0, !docked);
        float edge = size * (accent ? .56f : .50f);
        var hover = Dot(Box(disc.transform,"Hover",0,0,size,size),new Color32(255,255,255,26));
        hover.raycastTarget = false;
        Icon(disc.transform, glyph, (size-edge)/2, (size-edge)/2, edge, accent ? ActiveIcon : Paper);
        var button = AddButton(disc, apply);
        ((ViewerHintButton)button).BindHighlight(hover);
        return button;
    }

    internal void ToolHint(Button button, Func<string> label) =>
        ((ViewerHintButton)button).BindHint(this, label);

    internal void ShowHint(RectTransform anchor, string text)
    {
        if (!tooltip) return;
        hintAnchor = anchor;
        tooltipText.text = text;
        float scale = controls.scaleFactor;
        Vector2 viewport = new Vector2(Screen.width, Screen.height) / scale;
        Vector2 center = RectTransformUtility.WorldToScreenPoint(null, anchor.TransformPoint(anchor.rect.center)) / scale;
        float width = Mathf.Clamp(tooltipText.preferredWidth + 22, 56, viewport.x - 12);
        const float height = 32, gap = 6;
        tooltip.sizeDelta = new Vector2(width, height);
        float top = viewport.y - center.y - anchor.rect.height * .5f;
        float y = top >= height + gap + 4 ? top - height - gap : top + anchor.rect.height + gap;
        tooltip.anchoredPosition = new Vector2(Mathf.Clamp(center.x - width * .5f, 6, viewport.x - width - 6),
            -Mathf.Clamp(y, 4, viewport.y - height - 4));
        tooltip.SetAsLastSibling();
        tooltip.gameObject.SetActive(true);
    }

    internal void HideHint(RectTransform anchor)
    {
        if (!tooltip || hintAnchor != anchor) return;
        hintAnchor = null;
        tooltip.gameObject.SetActive(false);
    }

    static void SetIconState(Button button, Image image, bool selected)
    {
        State(button.image, selected, button.name=="T Pose" ? Color.clear : Surface);
        image.color = selected ? ActiveIcon : Muted;
        var caption = button.transform.Find("State label");
        if (caption) caption.GetComponent<Text>().color = image.color;
    }

    Text Heading(RectTransform sheet, string name)
    {
        var header = Box(sheet,"Drag header",0,0,WindowWidth-70,65);
        Fill(header,Color.clear,false);
        header.gameObject.AddComponent<ViewerWindowDrag>().Bind(sheet,root,MoveWindow);
        var icon = sheet == panel ? Glyph.Stocking : sheet == briefs || sheet == play ? Glyph.Hanger : sheet == lighting ? Glyph.Sun : sheet == poses ? Glyph.Pose : Glyph.Wind;
        Icon(sheet,icon,22,22,25,Accent);
        Icon(sheet,Glyph.Grip,310,24,21,new Color32(255,255,255,70));
        var close=Orb(sheet,"关闭",Glyph.Close,362,16,35,()=>TogglePanel(sheet));
        close.image.color=Surface;
        ToolHint(close,()=>Loc.T("关闭"));
        Rule(sheet,21,66,380,new Color32(255,255,255,36));
        return Label(Box(sheet,"Title",58,6,248,54),name,22,TextAnchor.MiddleLeft);
    }

    static Slider Track(Transform parent, string name, float x, float y, float w, float h)
    {
        var rect = Box(parent, name, x, y, w, h);
        Fill(rect, Color.clear, false);
        const float inset = 11f, handleSize = 18f, thickness = RailRadius * 2;
        var travel = Box(rect, "Travel", inset, 0, w - inset * 2, h);
        var rail = Box(travel, "Rail", 0, 0, 0, thickness);
        var progress = Box(travel, "Progress extent", 0, 0, 0, 0);
        var fill = Box(progress, "Progress", 0, 0, 0, thickness);
        void DrawRail(RectTransform bar, Color color)
        {
            bar.anchorMin = new Vector2(0, .5f);
            bar.anchorMax = new Vector2(1, .5f);
            bar.pivot = new Vector2(.5f, .5f);
            bar.anchoredPosition = Vector2.zero;
            var image = Dot(bar, color);
            image.raycastTarget = false;
        }
        DrawRail(rail, RailColor);
        DrawRail(fill, Accent);
        // Slider sizes the progress extent and positions the handle. The two
        // rails share a fixed height and retain their radius as their width changes.
        var knob = Box(travel, "Handle", 0, 0, handleSize, handleSize - h);
        knob.anchorMax = new Vector2(0, 1);
        knob.pivot = Vector2.one * .5f;
        var graphic = Dot(knob, Paper);
        Dot(Box(knob,"Core",5,5,8,8),Accent).raycastTarget=false;
        var control = rect.gameObject.AddComponent<Slider>();
        control.navigation = new Navigation { mode = Navigation.Mode.None };
        control.fillRect = progress;
        control.handleRect = knob;
        control.targetGraphic = graphic;
        return control;
    }

    void Level(Transform parent, string name, float y, float initial, Glyph on, Glyph off, Action<float> apply)
    {
        Label(Box(parent, name + " label", 18, y, 124, 54), name, 20, TextAnchor.MiddleLeft);
        var control = Track(parent, name + " level", 141, y, 190, 54);
        float saved = initial > 0 ? initial : .6f;
        var toggle = ButtonAt(parent, name + " toggle", 351, y + 6, 46, 42,
            () => control.value = control.value > 0 ? 0 : saved, false);
        var state = Icon(toggle.transform, on, 12, 10, 22, Paper);
        ToolHint(toggle, () => Loc.T(control.value > 0 ? "mute" : "unmute") + " · " + Loc.T(name));
        void UpdateLevel(float value)
        {
            if (value > 0) saved = value;
            state.sprite = glyphs[(int)(value > 0 ? on : off)];
            SetIconState(toggle, state, value > 0);
            apply(value);
        }
        control.SetValueWithoutNotify(initial);
        UpdateLevel(initial);
        control.onValueChanged.AddListener(UpdateLevel);
    }

    RectTransform Sheet(string name, float height)
    {
        var sheet = Box(root, name, 0, 0, WindowWidth, height);
        GlassCard(sheet, true);
        sheet.gameObject.AddComponent<WardrobeReveal>();
        return sheet;
    }

    void TogglePanel(RectTransform selected)
    {
        RefreshPoses();   // the actor starts his first pose after the menu is built
        if (exhibit && (selected == panel || selected == briefs)) return;
        openSheet = openSheet == selected ? null : selected;
        Layout();
        for(int i=0; i<sheets.Length; i++)
        {
            var sheet = sheets[i];
            bool show = openSheet == sheet;
            sheet.GetComponent<WardrobeReveal>().Show(show, portraitMode);
            State(tabs[i].image, show, Color.clear);
            tabIcons[i].color = show ? ActiveIcon : Paper;
        }
    }

    void BuildLighting(Transform previous, UnityEngine.Rendering.Universal.PlanerReflection reflection)
    {
        Heading(lighting, "光照");
        void CopySlider(string label, string source, int y, string suffix)
        {
            var originalControl = previous.Find(source).GetComponentInChildren<Slider>(true);
            Label(Box(lighting, label, 18, y, 133, 52), label, 20, TextAnchor.MiddleLeft);
            var control = Track(lighting, source, 145, y, 180, 52);
            var value = Label(Box(lighting, "Value", 328, y, 76, 52), "", 20);
            control.minValue = originalControl.minValue;
            control.maxValue = originalControl.maxValue;
            control.wholeNumbers = originalControl.wholeNumbers;
            string Format(float v)
            {
                if (source != "LightTime") return v.ToString("0") + suffix;
                int minutes = (720 + Mathf.RoundToInt(v * 720)) % 1440;
                return string.Format("{0:00}:{1:00}", minutes / 60, minutes % 60);
            }
            control.SetValueWithoutNotify(originalControl.value);
            value.text = Format(control.value);
            control.onValueChanged.AddListener(v =>
            {
                originalControl.value = v;
                value.text = Format(v);
            });
        }
        CopySlider("时间", "LightTime", 82, "");
        CopySlider("光线方向", "LightDir", 140, "°");
        if (reflection)
        {
            Label(Box(lighting, "Floor blur", 18, 198, 133, 52), "倒影模糊", 19, TextAnchor.MiddleLeft);
            var blur = Track(lighting, "Reflection blur", 145, 198, 180, 52);
            var value = Label(Box(lighting, "Value", 328, 198, 76, 52), "", 20);
            blur.maxValue = 12;
            blur.SetValueWithoutNotify(reflection.settings.blur);
            value.text = blur.value.ToString("0.0");
            blur.onValueChanged.AddListener(v =>
            {
                reflection.settings.blur = v;
                value.text = v.ToString("0.0");
            });
        }
        var toggles = previous.GetComponentsInChildren<Toggle>(true);
        void CopyToggle(string label, string source, Glyph icon, int x)
        {
            var old = Array.Find(toggles, t => t.transform.parent.name == source);
            if (!old) throw new InvalidOperationException("Missing lighting control: " + source);
            var button = ButtonAt(lighting, label, x+3, 268, 84, 64, () => old.isOn = !old.isOn, false);
            var image = Icon(button.transform, icon, 31, 8, 22, Paper);
            Label(Box(button.transform,"State label",1,32,82,27),label== "锁定光线" ? "锁定" : label,16);
            void Sync(bool enabled)
            {
                if (icon == Glyph.Lock) image.sprite = glyphs[(int)(enabled ? Glyph.Lock : Glyph.Unlock)];
                SetIconState(button, image, enabled);
            }
            button.onClick.AddListener(() => Sync(old.isOn));
            ToolHint(button, () => Loc.T(label) + ": " + Loc.T(old.isOn ? "开" : "关"));
            Sync(old.isOn);
        }
        CopyToggle("泛光", "Bloom", Glyph.Bloom, 18);
        CopyToggle("描边", "Outline", Glyph.Outline, 116);
        CopyToggle("边缘光", "Rim", Glyph.RimLight, 214);
        CopyToggle("锁定光线", "LockDir", Glyph.Lock, 312);
    }
    static readonly string[] Cuts = { "素色", "蕾丝", "缎纹", "菱格" };
    static readonly string[] Shades = { "紫罗兰", "黑色", "象牙白", "玫瑰粉", "酒红", "藏蓝", "浅紫", "薄荷绿" };
    static readonly Color32[] Palette =
    {
        new Color32(69,43,101,255), new Color32(32,28,42,255),
        new Color32(244,240,235,255), new Color32(224,147,163,255),
        new Color32(132,34,67,255), new Color32(29,54,102,255),
        new Color32(166,135,210,255), new Color32(107,188,177,255)
    };

    void BuildBriefs(Renderer lining)
    {
        var block = new MaterialPropertyBlock();
        var styles = new Button[Cuts.Length];
        var swatches = new Image[Palette.Length];
        int style = 0, shade = 0;
        Heading(briefs, "内装");
        var colorName = Label(Box(briefs,"Color",20,215,380,42),"",18,TextAnchor.MiddleLeft);

        void Apply()
        {
            Color color = Palette[shade];
            Color trim = Color.Lerp(color,new Color(1,.89f,1),.56f);
            Color mesh = Color.clear, shadow = Color.black;
            // The translucent net, embroidered thread and shaded silk take
            // different dyes. A clear mesh selects the original single dye.
            switch (shade)
            {
                case 2: // Pearl ivory with cool shadows
                    mesh = new Color32(150,142,166,255);
                    shadow = new Color32(151,145,169,255);
                    trim = new Color32(255,249,233,255);
                    break;
                case 3: // Blush silk and rose mesh
                    mesh = new Color32(145,64,91,255);
                    shadow = new Color32(135,62,90,255);
                    trim = new Color32(255,207,209,255);
                    break;
                case 5: // Ink blue with blue-grey embroidery
                    mesh = new Color32(12,26,57,255);
                    shadow = new Color32(10,21,47,255);
                    trim = new Color32(117,158,207,255);
                    break;
            }
            block.SetVector("_MeshDye",mesh.linear);
            block.SetVector("_ShadowDye",shadow.linear);
            block.SetFloat("_BriefStyle",style);
            block.SetVector("_BriefColor",color.linear);
            block.SetVector("_TrimColor",trim.linear);
            if (lining) lining.SetPropertyBlock(block);
            int shown = shade;
            Loc.Bind(colorName, () => Loc.T("选色") + "    " + Loc.T(Shades[shown]));
            for (int i=0;i<styles.Length;i++)
                Select(styles[i], i == style);
            for (int i=0;i<swatches.Length;i++)
                swatches[i].gameObject.SetActive(i == shade);
        }

        for (int i=0;i<styles.Length;i++)
        {
            int index = i;
            var button = ButtonAt(briefs,Cuts[i],22+i%2*196,88+i/2*61,180,45,()=>{
                style = index;
                Apply();
            });
            styles[i] = button;
        }
        for (int i=0;i<swatches.Length;i++)
        {
            int index = i;
            var button = ButtonAt(briefs,Shades[i],18+i%4*98,265+i/4*60,90,52,()=>{
                shade = index;
                Apply();
            }, false);
            button.image.color = Color.clear;
            var chip = Dot(Box(button.transform,"Swatch",25,6,40,40),Palette[i]);
            chip.raycastTarget = false;
            swatches[i] = Ring(chip.transform, "Selected color",-4,-4,48,48,Accent);
            swatches[i].raycastTarget = false;

        }
        Apply();
    }

    public WardrobePanel(Camera camera, StockingInteraction interaction, Renderer lining)
    {
        this.camera = camera;
        this.interaction = interaction;
        if (!uiFont) uiFont = Resources.Load<Font>("Stockings/KeqingUI");
        if (!uiFont) uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf"); // the menu font is not in the repository
        if (!glass) glass = new Material(Resources.Load<Shader>("Stockings/ViewerGlass")) { name = "Viewer glass UI" };
        original = GameObject.Find("Canvas").GetComponent<Canvas>();
        oldLighting = original.transform.Find("Panel").gameObject;
        var reflection = UnityEngine.Object.FindObjectOfType<UnityEngine.Rendering.Universal.PlanerReflection>();
        controls = new GameObject("WardrobeCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        controls.renderMode = RenderMode.ScreenSpaceOverlay;
        ViewerFrostFeature.Viewer = camera;
        ViewerFrostFeature.Overlay = controls;
        controls.pixelPerfect = false;
        controls.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
        controls.sortingOrder = original.sortingOrder + 1;
        root = Box(controls.transform, "Wardrobe", 0, 0, 0, 0);
        BuildStage();
        panel = Sheet("Styles", 580);
        briefs = Sheet("Briefs panel", 395);
        lighting = Sheet("Lighting", 357);
        ambience = Sheet("Ambience", 402);
        int poseRows = (ActorPoses.Keys.Length + 1) / 2, faceRows = (ActorLife.ExpressionKeys.Length + 2) / 3;
        float faceTop = 88 + poseRows * 61 + 46;
        poses = Sheet("Poses", faceTop + faceRows * 54 + 64);
        play = Sheet("Play", 392);
        sheets = new[]{panel,briefs,lighting,ambience,poses,play};
        navigation = Box(root,"Navigation",0,0,180,254);
        BuildNavigation();

        BuildBriefs(lining);
        BuildLighting(oldLighting.transform, reflection);
        oldLighting.SetActive(false);
        Heading(ambience, "环境");
        scenery = StageBackdrop.Ensure();
        var stageRoot = GameObject.Find("ActorStage");
        scenery.Anchor(stageRoot ? stageRoot.transform.position : Vector3.zero, camera.transform.position);
        // The two rooms only appear when their model is there.
        scenes = StageBackdrop.HasRooms ? new[] { 0, 1, 2, 3 } : new[] { 0, 3 };
        sceneButtons = new Button[scenes.Length];
        for (int i = 0; i < sceneButtons.Length; i++)
        {
            int index = scenes[i];
            float step = 384f / scenes.Length;
            sceneButtons[i] = ButtonAt(ambience, StageBackdrop.SceneKeys[index], 22 + i * step, 81, step - 6, 44, () =>
            {
                scenery.SetScene((StageBackdrop.Scene)index);
                RefreshBackdrop();
            });
        }
        paintMarks = new Image[StageBackdrop.Palette.Length];
        for (int i = 0; i < paintMarks.Length; i++)
        {
            int index = i;
            var swatch = Box(ambience, "Paint " + i, 22 + i * 64, 137, 52, 34);
            AddButton(Fill(swatch, StageBackdrop.Palette[i]), () =>
            {
                scenery.SetPaint(index);
                RefreshBackdrop();
            });
            paintMarks[i] = Fill(Box(ambience, "Paint mark " + i, 22 + i * 64 + 16, 176, 20, 4), Paper);
        }
        RefreshBackdrop();
        Heading(poses, "姿势");
        poseButtons = new Button[ActorPoses.Keys.Length];
        for (int i = 0; i < poseButtons.Length; i++)
        {
            int index = i;
            poseButtons[i] = ButtonAt(poses, ActorPoses.Keys[i], 22 + i % 2 * 196, 88 + i / 2 * 61, 180, 45, () =>
            {
                Posing?.SetPose(index);
                RefreshPoses();
            });
        }
        Label(Box(poses, "Expression label", 22, faceTop - 42, 300, 36), "表情", 18, TextAnchor.MiddleLeft);
        faceButtons = new Button[ActorLife.ExpressionKeys.Length];
        for (int i = 0; i < faceButtons.Length; i++)
        {
            int index = i;
            faceButtons[i] = ButtonAt(poses, ActorLife.ExpressionKeys[i], 22 + i % 3 * 128, faceTop + i / 3 * 54, 120, 44, () =>
            {
                Living?.SetExpression(index);
                RefreshPoses();
            });
            faceButtons[i].GetComponentInChildren<Text>(true).fontSize = 16;
        }
        ButtonAt(poses, "夸奖", 214, faceTop + faceRows * 54 + 6, 184, 44, () => Living?.Praise());
        followButton = ButtonAt(poses, "跟随视线", 22, faceTop + faceRows * 54 + 6, 184, 44, () =>
        {
            if (Living) Living.followPointer = !Living.followPointer;
            RefreshPoses();
        });
        Level(ambience, "背景音乐", 201, interaction.audio.Music, Glyph.Volume, Glyph.Muted, v => interaction.audio.Music = v);
        Level(ambience, "织物音效", 266, interaction.audio.Effects, Glyph.Volume, Glyph.Muted, v => interaction.audio.Effects = v);
        BuildPlay();
        windRow = Box(ambience, "Character wind", 0, 331, WindowWidth, 54);
        Level(windRow, "微风", 0, interaction.Wind, Glyph.Wind, Glyph.WindOff, v => interaction.Wind = v);

        title = Heading(panel, "");
        var wardrobe = interaction.wardrobe;
        frames = new Image[wardrobe.styles.Length];
        int hemCount = 0;
        foreach (var style in wardrobe.styles)
            if (style.HasHem) hemCount++;
        var tabs = HosieryFilterBar.Tabs(true);
        allStyles = ButtonAt(panel, "全部", tabs.x, 78, tabs.z, 38, () => FilterStyles(false));
        thighStyles = ButtonAt(panel, "过膝", tabs.y, 78, tabs.z, 38, () => FilterStyles(true));
        originalStyle = ButtonAt(panel, "原始服装", HosieryFilterBar.OriginalX, 80,
            HosieryFilterBar.OriginalWidth, tabs.w, () =>
        {
            if (alternate) alternate.SelectStyle(-1);
            else return;
            Refresh();
        });
        originalStyle.gameObject.SetActive(false);
        foreach (var tab in new[] { allStyles, thighStyles, originalStyle })
            tab.GetComponentInChildren<Text>(true).fontSize = 17;
        int allCount = frames.Length, thighCount = hemCount;
        Loc.Bind(allStyles.GetComponentInChildren<Text>(true), () => Loc.T("全部") + " " + allCount);
        Loc.Bind(thighStyles.GetComponentInChildren<Text>(true), () => Loc.T("过膝") + " " + thighCount);
        thighStyles.interactable = hemCount > 0;

        styleViewport = Box(panel, "Styles viewport", 18, StyleListTop, StyleListWidth, 320);
        Fill(styleViewport, Color.clear, false);
        styleViewport.gameObject.AddComponent<RectMask2D>();
        styleContent = Box(styleViewport, "Styles content", 0, 0, StyleListWidth, 320);
        styleScroll = styleViewport.gameObject.AddComponent<ScrollRect>();
        styleScroll.viewport = styleViewport;
        styleScroll.content = styleContent;
        styleScroll.horizontal = false;
        styleScroll.vertical = true;
        styleScroll.movementType = ScrollRect.MovementType.Clamped;
        styleScroll.scrollSensitivity = 41;
        styleScroll.decelerationRate = .085f;
        styleScroll.inertia = true;
        styleScrollRail = Box(panel, "Styles scroll hint", 410, StyleListTop, 3, 320);
        Fill(styleScrollRail, new Color32(128, 67, 218, 72)).raycastTarget = false;
        styleScrollThumb = Box(styleScrollRail, "Position", 0, 0, 3, 40);
        Fill(styleScrollThumb, new Color32(255, 255, 255, 120)).raycastTarget = false;
        styleScroll.onValueChanged.AddListener(_ => UpdateStyleScrollHint());
        for (int i = 0; i < frames.Length; i++)
        {
            int index = i;
            var style = wardrobe.styles[i];
            var rect = Box(styleContent, style.title, i % 3 * 131, i / 3 * 107, 126, 101);
            frames[i] = Fill(rect, Surface);

            AddButton(frames[i], () =>
            {
                if (alternate) alternate.SelectStyle(index);
                else interaction.SelectStyle(index);
                Refresh();
            });
            var preview = Box(rect, "Preview", 4, 4, 116, 66).gameObject.AddComponent<AtelierPreview>();
            preview.material = glass;
            preview.texture = style.preview;
            preview.enabled = style.preview;
            preview.raycastTarget = false;
            Label(Box(rect, "Name", 3, 70, 120, 28), style.title, 18);
            var check = Dot(Box(rect,"Selected",8,8,19,19),Accent);
            check.raycastTarget=false;
            Icon(check.transform,Glyph.Check,2,2,15,Paper);
            check.gameObject.AddComponent<AtelierCheck>();
            check.gameObject.SetActive(false);
        }
        glossLabel = Box(panel, "Gloss", 18, 488, 86, 44);
        Label(glossLabel, "光泽", 18, TextAnchor.MiddleLeft);
        slider = Track(panel, "Sheen", 87, 488, 249, 44);
        glossValue = Label(Box(slider.transform,"Amount",250,0,68,44),"",17);
        glossValue.color=Accent;
        slider.onValueChanged.AddListener(v => glossValue.text=Mathf.RoundToInt(v*100)+"%");
        slider.onValueChanged.AddListener(v =>
        {
            if (alternate) alternate.SetGloss(v);
            else wardrobe.SetGloss(v);
        });

        bottom = Box(root, "Actions", 18, 0, 0, 0);
        undo = Orb(bottom, "撤销", Glyph.Undo, 0, 0, ToolSize, camera.GetComponent<CameraController>().UndoTear);
        repair = Orb(bottom, "修复丝袜", Glyph.Repair, ToolStep, 0, ToolSize, camera.GetComponent<CameraController>().Repair);
        unpin = Orb(bottom, "全部解锁", Glyph.Unpin, 2 * ToolStep, 0, ToolSize, interaction.ReleaseAll);
        ToolHint(undo, () => Loc.T("撤销") + "  Ctrl+Z");
        ToolHint(repair, () => Loc.T("修复丝袜"));
        ToolHint(unpin, () => Loc.T("全部解锁"));
        hint = Label(Box(bottom, "Pin hint", 0, -48, 384, 42), "按 F 固定裙摆", 21, TextAnchor.MiddleLeft);
        hint.color = Paper;

        for (int i = 0; i < pins.Length; i++)
        {
            int index = i;
            pins[i] = Orb(root, "解开固定点", Glyph.Close, 0, 0, 40, () => interaction.ReleasePin(index));
            ToolHint(pins[i], () => Loc.T("解开固定点"));
        }

        tools = Box(root, "Tools", 0, 20, 3 * ToolStep + ToolSize, ToolSize);
        dockGlass = GlassCard(Box(tools,"Control strip",0,0,244,64));
        var viewer = camera.GetComponent<CameraController>();
        poseButton = Orb(tools, "T Pose", Glyph.Pose, 0, 0, ToolSize, viewer.ToggleTPose);
        poseIcon = poseButton.transform.Find("Icon").GetComponent<Image>();
        resetView = Orb(tools, "归位", Glyph.Reset, ToolStep, 0, ToolSize, viewer.ResetView);
        takePhoto = Orb(tools, "截图", Glyph.Camera, 2 * ToolStep, 0, ToolSize, Capture, true);
        visibility = Orb(tools, "隐藏界面", Glyph.EyeOff, 3 * ToolStep, 0, ToolSize, ToggleVisibility);
        visibilityIcon = visibility.transform.Find("Icon").GetComponent<Image>();

        tooltip = Box(controls.transform, "Button hint", 0, 0, 100, 32);
        var tooltipGlass = Fill(tooltip, new Color32(44, 29, 39, 236));
        tooltipGlass.material = glass;
        tooltipGlass.raycastTarget = false;
        tooltipText = Label(Box(tooltip, "Text", 0, 0, 0, 0), "", 17);
        tooltipText.rectTransform.anchorMin = Vector2.zero;
        tooltipText.rectTransform.anchorMax = Vector2.one;
        tooltipText.color = Paper;
        tooltip.gameObject.SetActive(false);
        ToolHint(poseButton, () => alternate || exhibit ? Loc.T(Paused ? "播放待机" : "暂停待机") : Paused ? Loc.T("恢复动作") : Loc.T("关闭动作") + "  T Pose");
        ToolHint(resetView, () => Loc.T("归位"));
        ToolHint(takePhoto, () => Loc.T("截图") + "  P");
        ToolHint(visibility, () => Loc.T(hidden ? "显示界面" : "隐藏界面") + "  H");
        screenshot = controls.gameObject.AddComponent<ViewerScreenshot>();
        var note = Box(controls.transform, "Screenshot status", 0, 0, 244, 46);
        Plate(note);
        note.GetComponent<Image>().raycastTarget = false;
        notice = Label(Box(note, "Message", 0, 0, 244, 46), "", 22);
        notice.color = Paper;
        note.gameObject.SetActive(false);
        roster = new CharacterRosterPanel(this, root, viewer);
#if UNITY_EDITOR
        BuildEditorCreator();
#endif
        Refresh();
        Tick();
    }

    public void Capture()
    {
        screenshot.Save(controls, alternate && alternate.Stockings != null ? alternate.Stockings : interaction, saved =>
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            notice.text = Loc.T(saved ? "已发起下载" : "截图失败");
#else
            notice.text = Loc.T(saved ? "截图已保存" : "截图失败");
#endif
            noticeUntil = Time.unscaledTime + 2.7f;
        });
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void SilkCreatorLinksVisible(int visible);
#endif

    internal void SetCharacterLoading(bool value) => roster.SetLoading(value);

    internal void SetCharacter(string id, StarRailWardrobeActor actor, ShowcaseActor display)
    {
        alternate = actor;
        exhibit = display;
        if (exhibit)
        {
            if (openSheet == briefs || openSheet == panel) openSheet = null;
            panel.gameObject.SetActive(false);
            briefs.gameObject.SetActive(false);
            for (int i = 0; i < 2; i++)
            {
                State(tabs[i].image, false, Color.clear);
                tabIcons[i].color = Paper;
            }
        }
        bottom.gameObject.SetActive(!exhibit);
        if (actor && openSheet==briefs) TogglePanel(briefs);
        // Stocking fabric styles mean nothing on an authored male rig (Manato).
        bool fabricTab = !exhibit && !(actor && actor.authoredRig);
        tabs[0].gameObject.SetActive(fabricTab);
        if (!fabricTab && openSheet == panel) TogglePanel(panel);
        tabs[1].gameObject.SetActive(!actor && !exhibit);
        bool posable = Posing && Posing.Available;
        tabs[4].gameObject.SetActive(posable);
        if (!posable && openSheet == poses) TogglePanel(poses);
        tabs[5].gameObject.SetActive(Living);
        if (!Living && openSheet == play) TogglePanel(play);
        poseButton.gameObject.SetActive(!hidden && HasPose);
        if (scenery) { scenery.SetCharacter(id); RefreshBackdrop(); }
        SetIdentity(id);
        bool wind = !exhibit && (!actor || actor.Stockings?.body.HasOutfit == true);
        windRow.gameObject.SetActive(wind);
        ambience.sizeDelta = new Vector2(WindowWidth, wind ? 402 : 337);
        originalStyle.gameObject.SetActive(actor);
        roster.SetSelected(id);
        Refresh();
        Layout();
        Tick();
    }

    internal void SetWallpaperPresentation(bool interactive)
    {
        // The normal H shortcut leaves one show button. The desktop host
        // hides every overlay until the user explicitly enters edit mode.
        controls.enabled = interactive;
        if (interactive) { if(hidden)ToggleVisibility(); Layout(); Refresh(); }
    }

    float SavedSlider(Transform parent,string name,float fallback)
    {
        var child = parent.Find(name);
        var value = child ? child.GetComponent<Slider>() : null;
        return value ? value.value : fallback;
    }

    void RestoreSlider(Transform parent,string name,float value)
    {
        var child = parent.Find(name);
        var slider = child ? child.GetComponent<Slider>() : null;
        if (slider && !float.IsNaN(value) && !float.IsInfinity(value))
            slider.value = Mathf.Clamp(value,slider.minValue,slider.maxValue);
    }

    Toggle FindOldToggle(string source) => Array.Find(oldLighting.GetComponentsInChildren<Toggle>(true),
        t => t.transform.parent.name == source);

    bool SavedToggle(string source) { var t = FindOldToggle(source); return t && t.isOn; }

    void RestoreToggle(string source,string label,bool value)
    {
        var toggle = FindOldToggle(source);
        var button = lighting.Find(label);
        if (toggle && button && toggle.isOn != value) button.GetComponent<Button>().onClick.Invoke();
    }

    internal void CaptureWallpaperControls(WallpaperSnapshot state)
    {
        state.lightTime = SavedSlider(lighting,"LightTime",0);
        state.lightDirection = SavedSlider(lighting,"LightDir",168);
        state.floorBlur = SavedSlider(lighting,"Reflection blur",3.5f);
        state.music = interaction.audio.Music;
        state.effects = interaction.audio.Effects;
        state.wind = interaction.Wind;
        state.bloom = SavedToggle("Bloom");
        state.outline = SavedToggle("Outline");
        state.rim = SavedToggle("Rim");
        state.lockLight = SavedToggle("LockDir");
        state.scene = (int)scenery.Current; state.paint = scenery.Paint;
        if (Posing) state.pose = Posing.Current;
    }

    internal void RestoreWallpaperControls(WallpaperSnapshot state)
    {
        RestoreToggle("LockDir","锁定光线",false);
        RestoreSlider(lighting,"LightTime",state.lightTime);
        RestoreSlider(lighting,"LightDir",state.lightDirection);
        RestoreSlider(lighting,"Reflection blur",state.floorBlur);
        RestoreSlider(ambience,"背景音乐 level",state.music);
        RestoreSlider(ambience,"织物音效 level",state.effects);
        RestoreSlider(windRow,"微风 level",state.wind);
        RestoreToggle("Bloom","泛光",state.bloom);
        RestoreToggle("Outline","描边",state.outline);
        RestoreToggle("Rim","边缘光",state.rim);
        RestoreToggle("LockDir","锁定光线",state.lockLight);
        scenery.SetPaint(state.paint);
        scenery.SetScene((StageBackdrop.Scene)Mathf.Clamp(state.scene, 0, StageBackdrop.SceneKeys.Length - 1));
        Posing?.SetPose(Mathf.Clamp(state.pose, 0, ActorPoses.Keys.Length - 1));
        RefreshBackdrop(); RefreshPoses();
        Refresh();
    }

    public void ToggleVisibility()
    {
        hidden = !hidden;
#if UNITY_WEBGL && !UNITY_EDITOR
        SilkCreatorLinksVisible(hidden ? 0 : 1);
#endif
        root.gameObject.SetActive(!hidden);
        tools.SetParent(hidden ? controls.transform : root, false);
        poseButton.gameObject.SetActive(!hidden && HasPose);
        resetView.gameObject.SetActive(!hidden);
        takePhoto.gameObject.SetActive(!hidden);
        visibilityIcon.sprite = glyphs[(int)(hidden ? Glyph.Eye : Glyph.EyeOff)];
        tooltip.gameObject.SetActive(false);
        PlaceTools(Screen.width / controls.scaleFactor, Screen.height / controls.scaleFactor);
    }

    StageBackdrop scenery;
    Button[] sceneButtons;
    int[] scenes;
    Image[] paintMarks;

    void RefreshBackdrop()
    {
        if (!scenery || sceneButtons == null) return;
        for (int i = 0; i < sceneButtons.Length; i++) Select(sceneButtons[i], scenes[i] == (int)scenery.Current);
        for (int i = 0; i < paintMarks.Length; i++) paintMarks[i].enabled = i == scenery.Paint;
    }

    // Clothing layers and little games with an authored actor.
    ActorOutfit Outfit => alternate ? alternate.GetComponent<ActorOutfit>() : null;
    Button[] layerButtons;

    void BuildPlay()
    {
        Heading(play, "玩耍");
        Label(Box(play, "Clothes label", 22, 76, 300, 36), "服装", 18, TextAnchor.MiddleLeft);
        layerButtons = new[]
        {
            ButtonAt(play, "外套", 22, 118, 184, 48, () =>
            {
                Outfit.SetCoat(!Outfit.Coat);
                if (Outfit.Coat) Living?.Dressing("Warm again.", "Так теплее.", false);
                else Living?.Dressing("Yeah, it was getting hot.", "Да, жарковато стало.", false);
            }),
            ButtonAt(play, "背心", 214, 118, 184, 48, () =>
            {
                Outfit.SetTank(!Outfit.Tank);
                if (Outfit.Tank) Living?.Dressing("Seen enough?", "Насмотрелся?", false);
                else Living?.Dressing("H-hey, don't stare...", "Э-эй, не пялься...", true);
            }),
            ButtonAt(play, "长裤", 22, 174, 184, 48, () =>
            {
                Outfit.SetLong(!Outfit.Long);
                if (Outfit.Long) Living?.Dressing("Back to normal.", "Вот, как обычно.", false);
                else Living?.Dressing("Shorts? Good for a run.", "Шорты? Для пробежки самое то.", false);
            }),
        };
        ButtonAt(play, "全部穿上", 214, 174, 184, 48, () =>
        {
            if (Outfit.Dressed) return;
            Outfit.DressUp();
            Living?.Dressing("All set.", "Всё, я готов.", false);
        });
        foreach (var b in layerButtons) b.onClick.AddListener(RefreshPoses);
        play.Find("全部穿上").GetComponent<Button>().onClick.AddListener(RefreshPoses);
        gamesLabel = Box(play, "Games label", 22, 230, 300, 36);
        Label(gamesLabel, "一起玩", 18, TextAnchor.MiddleLeft);
        for (int i = 0; i < ActorLife.GameKeys.Length; i++)
        {
            var what = (ActorLife.Game)i;
            var button = ButtonAt(play, ActorLife.GameKeys[i], 22 + i % 2 * 192, 272 + i / 2 * 54, 184, 46, () => Living?.Play(what));
            button.GetComponentInChildren<Text>(true).fontSize = 16;
        }
    }

    RectTransform gamesLabel;

    // The games move up into the place of clothes he does not have.
    void PlaceGames(float up)
    {
        gamesLabel.anchoredPosition = new Vector2(gamesLabel.anchoredPosition.x, up - 230);
        for (int i = 0; i < ActorLife.GameKeys.Length; i++)
        {
            var b = (RectTransform)play.Find(ActorLife.GameKeys[i]);
            b.anchoredPosition = new Vector2(b.anchoredPosition.x, up - 272 - i / 2 * 54);
        }
        play.sizeDelta = new Vector2(play.sizeDelta.x, 392 - up);
    }

    void RefreshPoses()
    {
        if (poseButtons == null) return;
        int current = Posing ? Posing.Current : 0;
        for (int i = 0; i < poseButtons.Length; i++) Select(poseButtons[i], i == current);
        int face = Living ? Living.Expression : 0;
        for (int i = 0; i < faceButtons.Length; i++) Select(faceButtons[i], i == face);
        Select(followButton, Living && Living.followPointer);
        if (layerButtons == null) return;
        // Only what this character really has: no clothes row without a layer,
        // no tail button without a tail.
        play.Find("Clothes label").gameObject.SetActive(Outfit);
        layerButtons[0].gameObject.SetActive(Outfit);
        PlaceGames(!Outfit ? 154 : Outfit.HasLayers ? 0 : 56);
        var tail = play.Find("摇尾巴");
        var springs = alternate ? alternate.GetComponent<SpringBones>() : null;
        if (tail) tail.gameObject.SetActive(springs && springs.HasTail);
        if (!Outfit)
        {
            layerButtons[1].gameObject.SetActive(false);
            layerButtons[2].gameObject.SetActive(false);
            play.Find("全部穿上").gameObject.SetActive(false);
            return;
        }
        // A cape or a coat over finished clothes is one layer; Manato has three.
        bool all = Outfit.HasLayers;
        layerButtons[1].gameObject.SetActive(all);
        layerButtons[2].gameObject.SetActive(all);
        play.Find("全部穿上").gameObject.SetActive(all);
        Loc.Bind(layerButtons[0].GetComponentInChildren<Text>(true), () => Loc.T(all ? "外套" : "披风"));
        Select(layerButtons[0], Outfit.Coat);
        Select(layerButtons[1], Outfit.Tank);
        Select(layerButtons[2], Outfit.Long);
    }

    public void Refresh()
    {
        RefreshPoses();
        var w = interaction.wardrobe;
        int index = alternate ? alternate.StyleIndex : w.Index;
        string styleKey = index >= 0 ? w.styles[index].title : "原始服装";
        Loc.Bind(title, () => Loc.T("丝袜") + "    " + Loc.T(styleKey));
        slider.SetValueWithoutNotify(alternate ? alternate.Gloss : w.Gloss);
        slider.interactable = index >= 0;
        glossValue.text = index < 0 ? "-" : Mathf.RoundToInt(slider.value*100)+"%";
        Select(originalStyle, index < 0);
        for (int i = 0; i < frames.Length; i++)
        {
            bool selected = i == index;
            State(frames[i], selected, Surface);
            frames[i].transform.Find("Selected").gameObject.SetActive(selected);
            frames[i].GetComponentInChildren<Text>(true).color = selected ? ActiveIcon : TextInk;
        }
    }

    void FilterStyles(bool hemOnly)
    {
        if (thighHighOnly == hemOnly) return;
        thighHighOnly = hemOnly;
        Vector2 position = panel.anchoredPosition;
        styleScroll.StopMovement();
        styleContent.anchoredPosition = Vector2.zero;
        // Filtering is purely visual: never select a style or reload its tears.
        Layout();
        panel.anchoredPosition = ClampWindow(panel, position);
    }

    void UpdateStyleScrollHint()
    {
        float view = styleViewport.rect.height;
        float content = styleContent.rect.height;
        float range = Mathf.Max(0, content - view);
        bool scrollable = range > .5f;
        styleScrollRail.gameObject.SetActive(scrollable);
        if (!scrollable) return;
        float thumb = Mathf.Clamp(view * view / Mathf.Max(content, 1), 24, view);
        styleScrollThumb.sizeDelta = new Vector2(3, thumb);
        float progress = Mathf.Clamp01(styleContent.anchoredPosition.y / range);
        styleScrollThumb.anchoredPosition = new Vector2(0, -(view - thumb) * progress);
    }

    // Upright phones have no room for the guide: it shows for the first moments only.
    bool ShowGuide => !portraitMode || MobileQuality.On && !openSheet && Time.unscaledTime < 15;

    public void Tick()
    {
        if (!controls.enabled) return;
        if (layoutWidth != Screen.width || layoutHeight != Screen.height) Layout();
        notice.transform.parent.gameObject.SetActive(Time.unscaledTime < noticeUntil);
        if (hidden) return;
#if UNITY_EDITOR
        TickEditorCreator();
#endif
        bool posing = Paused;
        if (displayedTPose != posing)
        {
            displayedTPose = posing;
            poseIcon.sprite = glyphs[(int)(posing ? Glyph.Play : alternate || exhibit ? Glyph.Pause : Glyph.Pose)];
            SetIconState(poseButton, poseIcon, posing);
        }
        if (exhibit)
        {
            gesturing.gameObject.SetActive(ShowGuide);
            foreach (var pin in pins) pin.gameObject.SetActive(false);
            return;
        }
        bool damaged = alternate ? (alternate.Stockings != null ? alternate.WearingStockings && alternate.Stockings.Count>0 : alternate.StyleIndex>=0)
            : interaction.Count>0;
        undo.gameObject.SetActive(damaged);
        repair.gameObject.SetActive(damaged);
        var skirt = interaction.body?.skirt;
        int pinCount = skirt != null ? skirt.Count : 0;
        unpin.gameObject.SetActive(!alternate && !interaction.ShowingTPose && pinCount > 0);
        ((RectTransform)unpin.transform).anchoredPosition = new Vector2(damaged ? 2 * ToolStep : 0, 0);
        string instruction = alternate || skirt == null ? "" : Loc.T(interaction.body.CanPin ? "按 F 固定裙摆" : skirt.Held ? "请先解开一个固定点" : "");
        if (hint.text != instruction) hint.text = instruction;
        hint.gameObject.SetActive(instruction.Length > 0);
        gesturing.gameObject.SetActive(ShowGuide && !damaged && !unpin.gameObject.activeSelf && instruction.Length==0);
        for (int i = 0; i < pins.Length; i++)
        {
            bool show = !alternate && !interaction.ShowingTPose && i < pinCount;
            Vector3 point = show ? camera.WorldToScreenPoint(skirt.PinWorld(i)) : Vector3.zero;
            show = show && point.z > 0 && point.x >= 0 && point.x <= Screen.width && point.y >= 0 && point.y <= Screen.height;
            pins[i].gameObject.SetActive(show);
            if (show)
                ((RectTransform)pins[i].transform).anchoredPosition =
                    new Vector2(point.x, point.y - Screen.height) / controls.scaleFactor + new Vector2(-20, 20);
        }
    }

    public void Dispose()
    {
#if UNITY_EDITOR
        DisposeEditorCreator();
#endif
        if (oldLighting) oldLighting.SetActive(true);
        if (ViewerFrostFeature.Overlay == controls)
        {
            ViewerFrostFeature.Viewer = null;
            ViewerFrostFeature.Overlay = null;
        }
        roster?.Dispose();
        if (controls) UnityEngine.Object.Destroy(controls.gameObject);
        if (glass) UnityEngine.Object.Destroy(glass);
        glass = null;
    }
}
