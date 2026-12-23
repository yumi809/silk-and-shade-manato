using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// UI language: English by default, Russian as the alternative. Keys are the
// original Chinese captions of the upstream viewer (they also name objects),
// so the layout code keeps them and only the displayed text is translated.
internal static class Loc
{
    internal enum Lang { En, Ru }
    const string PrefKey = "SilkAndShade.Lang";

    static Lang? current;
    internal static Lang Current
    {
        get
        {
            if (current == null) current = PlayerPrefs.GetInt(PrefKey, Native()) == 1 ? Lang.Ru : Lang.En;
            return current.Value;
        }
    }

    internal static event Action Changed;
    static readonly Dictionary<Text, Func<string>> bound = new Dictionary<Text, Func<string>>();

    // Until a language is picked: the one of the computer or phone.
    static int Native()
    {
        var system = Application.systemLanguage;
        return system == SystemLanguage.Russian || system == SystemLanguage.Ukrainian || system == SystemLanguage.Belarusian ? 1 : 0;
    }

    internal static void Set(Lang lang)
    {
        if (lang == Current) return;
        current = lang;
        PlayerPrefs.SetInt(PrefKey, lang == Lang.Ru ? 1 : 0);
        var dead = new List<Text>();
        foreach (var pair in bound)
            if (pair.Key) pair.Key.text = pair.Value();
            else dead.Add(pair.Key);
        foreach (var text in dead) bound.Remove(text);
        Changed?.Invoke();
    }

    internal static void Toggle() => Set(Current == Lang.En ? Lang.Ru : Lang.En);

    internal static bool Known(string key) => key != null && Table.ContainsKey(key);

    internal static string T(string key)
    {
        if (key == null) return "";
        if (!Table.TryGetValue(key, out var pair)) return key;
        return Current == Lang.Ru ? pair[1] : pair[0];
    }

    // Keeps a text in step with the language. Rebinding replaces the old source.
    internal static void Bind(Text text, Func<string> source)
    {
        if (!text) return;
        bound[text] = source;
        text.text = source();
    }

    static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
    {
        // Characters
        { "狛野真斗", new[] { "Manato", "Манато" } },
        { "莱欧斯利", new[] { "Wriothesley", "Ризли" } },
        { "艾尔海森", new[] { "Alhaitham", "Аль-Хайтам" } },
        { "荒泷一斗", new[] { "Arataki Itto", "Аратаки Итто" } },
        { "那维莱特", new[] { "Neuvillette", "Нёвиллет" } },
        { "钟离", new[] { "Zhongli", "Чжун Ли" } },
        { "达达利亚", new[] { "Tartaglia", "Тарталья" } },
        { "卡维", new[] { "Kaveh", "Кавех" } },
        { "迪卢克", new[] { "Diluc", "Дилюк" } },
        { "菲林斯", new[] { "Flins", "Флинс" } },
        { "刻晴", new[] { "Keqing", "Кэ Цин" } },
        { "八重神子", new[] { "Yae Miko", "Яэ Мико" } },
        { "黄泉", new[] { "Acheron", "Ахерон" } },
        { "镜流", new[] { "Jingliu", "Цзинлю" } },
        { "没有模型", new[] { "No model", "Нет модели" } },
        { "请先准备模型", new[] { "See README, steps 2 to 4", "Смотри README, шаги 2–4" } },
        { "加载角色…", new[] { "Loading character…", "Загрузка персонажа…" } },

        // Stage and navigation
        { "拖动旋转     /     双指缩放", new[] { "Touch and drag   /   Pinch to zoom", "Трогай и тяни   /   Щипок — зум" } },
        { "拖动旋转     /     滚轮缩放", new[] { "Drag to rotate   /   Scroll to zoom", "Тяни — поворот   /   Колесо — зум" } },
        { "丝袜", new[] { "Fabric", "Ткань" } },
        { "内装", new[] { "Innerwear", "Бельё" } },
        { "光照", new[] { "Lighting", "Свет" } },
        { "环境", new[] { "Ambience", "Атмосфера" } },
        { "关闭", new[] { "Close", "Закрыть" } },
        // Poses
        { "姿势", new[] { "Pose", "Поза" } },
        { "玩耍", new[] { "Play", "Игра" } },
        { "服装", new[] { "Clothes", "Одежда" } },
        { "外套", new[] { "Jacket", "Куртка" } },
        { "披风", new[] { "Coat", "Плащ" } },
        { "背心", new[] { "Tank top", "Майка" } },
        { "长裤", new[] { "Long trousers", "Длинные штаны" } },
        { "全部穿上", new[] { "Dress up", "Одеть всё" } },
        { "一起玩", new[] { "Games", "Поиграть" } },
        { "挠痒", new[] { "Tickle", "Щекотать" } },
        { "挥手", new[] { "Wave", "Помахать" } },
        { "击掌", new[] { "High five", "Дай пять" } },
        { "秀肌肉", new[] { "Flex", "Мускулы" } },
        { "吓一跳", new[] { "Boo!", "Напугать" } },
        { "摇尾巴", new[] { "Wag tail", "Вилять" } },
        { "T字", new[] { "T-pose", "T-поза" } },
        { "放松", new[] { "Relaxed", "Свободно" } },
        { "抱臂", new[] { "Arms crossed", "Руки скрещены" } },
        { "叉腰", new[] { "Hands on hips", "Руки на поясе" } },
        { "单手叉腰", new[] { "Hand on hip", "Рука на поясе" } },
        { "捂心", new[] { "Hand on heart", "Рука на сердце" } },
        { "抱头", new[] { "Hands behind head", "Руки за головой" } },
        { "坐床", new[] { "Sitting", "Сидит" } },
        { "夸奖", new[] { "Praise", "Похвалить" } },
        { "星空", new[] { "Stars", "Звёзды" } },
        { "影棚", new[] { "Studio", "Студия" } },
        { "卧室", new[] { "Wise's room", "Комната Вайза" } },
        { "音像店", new[] { "Random Play", "Видеопрокат" } },
        { "抚胸", new[] { "Hand on heart", "Рука на сердце" } },
        { "表情", new[] { "Expression", "Эмоция" } },
        { "平静", new[] { "Calm", "Спокойный" } },
        { "微笑", new[] { "Smile", "Улыбка" } },
        { "坏笑", new[] { "Smirk", "Ухмылка" } },
        { "害羞", new[] { "Shy", "Смущён" } },
        { "惊讶", new[] { "Surprised", "Удивлён" } },
        { "生气", new[] { "Angry", "Сердит" } },
        { "眨眼", new[] { "Wink", "Подмигнуть" } },
        { "跟随视线", new[] { "Eyes follow cursor", "Взгляд за курсором" } },
        { "mute", new[] { "Mute", "Выключить" } },
        { "unmute", new[] { "Unmute", "Включить" } },

        // Lighting
        { "时间", new[] { "Time", "Время" } },
        { "光线方向", new[] { "Light angle", "Угол света" } },
        { "倒影模糊", new[] { "Reflection blur", "Размытие отражения" } },
        { "锁定", new[] { "Lock", "Фикс." } },
        { "锁定光线", new[] { "Lock light", "Фиксировать свет" } },
        { "开", new[] { "on", "вкл" } },
        { "关", new[] { "off", "выкл" } },
        { "泛光", new[] { "Bloom", "Свечение" } },
        { "描边", new[] { "Outline", "Контур" } },
        { "边缘光", new[] { "Rim light", "Подсветка" } },

        // Innerwear
        { "素色", new[] { "Plain", "Гладкое" } },
        { "蕾丝", new[] { "Lace", "Кружево" } },
        { "缎纹", new[] { "Satin", "Атлас" } },
        { "菱格", new[] { "Argyle", "Ромбы" } },
        { "选色", new[] { "Color", "Цвет" } },
        { "紫罗兰", new[] { "Violet", "Фиалковый" } },
        { "黑色", new[] { "Black", "Чёрный" } },
        { "象牙白", new[] { "Ivory", "Айвори" } },
        { "玫瑰粉", new[] { "Rose", "Розовый" } },
        { "酒红", new[] { "Wine", "Бордовый" } },
        { "藏蓝", new[] { "Navy", "Тёмно-синий" } },
        { "浅紫", new[] { "Lilac", "Сиреневый" } },
        { "薄荷绿", new[] { "Mint", "Мятный" } },

        // Ambience
        { "背景音乐", new[] { "Music", "Музыка" } },
        { "织物音效", new[] { "Fabric sounds", "Звук ткани" } },
        { "微风", new[] { "Breeze", "Ветер" } },

        // Fabric panel
        { "全部", new[] { "All", "Все" } },
        { "过膝", new[] { "Thigh-high", "Выше колена" } },
        { "原始服装", new[] { "Original outfit", "Исходный наряд" } },
        { "光泽", new[] { "Gloss", "Блеск" } },
        { "撤销", new[] { "Undo", "Отменить" } },
        { "修复丝袜", new[] { "Repair", "Починить" } },
        { "全部解锁", new[] { "Release all", "Отпустить всё" } },
        { "按 F 固定裙摆", new[] { "Press F to pin the hem", "F — закрепить край" } },
        { "解开固定点", new[] { "Release pin", "Снять закрепку" } },
        { "请先解开一个固定点", new[] { "Release a pin first", "Сначала снимите закрепку" } },

        // Tools
        { "归位", new[] { "Reset view", "Сбросить вид" } },
        { "截图", new[] { "Photo", "Снимок" } },
        { "隐藏界面", new[] { "Hide UI", "Скрыть интерфейс" } },
        { "显示界面", new[] { "Show UI", "Показать интерфейс" } },
        { "播放待机", new[] { "Play idle", "Включить анимацию" } },
        { "暂停待机", new[] { "Pause idle", "Пауза анимации" } },
        { "恢复动作", new[] { "Resume pose", "Вернуть позу" } },
        { "关闭动作", new[] { "Pose off", "Выключить позу" } },
        { "已发起下载", new[] { "Download started", "Загрузка начата" } },
        { "截图失败", new[] { "Photo failed", "Снимок не удался" } },
        { "截图已保存", new[] { "Photo saved", "Снимок сохранён" } },
        { "touch", new[] { "Touch", "Касание" } },

        // Fabric styles (Wardrobe.asset titles)
        { "星月原款", new[] { "Original", "Оригинал" } },
        { "极薄黑丝", new[] { "Sheer Black", "Тонкий чёрный" } },
        { "经典黑丝", new[] { "Classic Black", "Классический чёрный" } },
        { "亮面黑丝", new[] { "Glossy Black", "Глянцевый чёрный" } },
        { "珍珠白丝", new[] { "Pearl White", "Жемчужный белый" } },
        { "自然肤色", new[] { "Natural Nude", "Телесный" } },
        { "烟灰渐变", new[] { "Smoke Fade", "Дымчатый градиент" } },
        { "紫晶丝缎", new[] { "Amethyst Satin", "Аметистовый атлас" } },
        { "花卉蕾丝", new[] { "Floral Lace", "Цветочное кружево" } },
        { "菱格提花", new[] { "Diamond Jacquard", "Жаккард ромб" } },
        { "细网丝袜", new[] { "Fine Fishnet", "Мелкая сетка" } },
        { "蕾丝过膝袜", new[] { "Lace Thigh-High", "Кружево выше колена" } },
        { "曜黑过膝", new[] { "Obsidian Thigh-High", "Чёрный выше колена" } },
        { "雪绒双线", new[] { "Snow Velvet", "Снежный бархат" } },
        { "紫晶渐变", new[] { "Amethyst Fade", "Аметистовый градиент" } },
        { "菱纹过膝", new[] { "Argyle Thigh-High", "Ромбы выше колена" } },
        { "星点薄纱", new[] { "Starry Tulle", "Звёздный тюль" } },
    };
}
