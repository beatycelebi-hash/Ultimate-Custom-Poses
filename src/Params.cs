// Human-readable parameter catalogue + presets for the MDRG Live2D models.
// Ranges were read from the game's interaction model (model_35079096.moc3).
using System.Collections.Generic;

namespace MacTools
{
    public class ParamInfo
    {
        public int Group; public string Name; public string Hint;
        public ParamInfo(int g, string n, string h) { Group = g; Name = n; Hint = h; }
    }

    public class Preset
    {
        public string Name; public int Kind; // 0 = emotion, 1 = pose, 2 = tail, 3 = figure, 4 = legs
        public Dictionary<string, float> Values = new Dictionary<string, float>();
        public Preset(string name, int kind, params object[] kv)
        {
            Name = name; Kind = kind;
            for (int i = 0; i + 1 < kv.Length; i += 2) Values[(string)kv[i]] = kv[i + 1] is int ? (float)(int)kv[i + 1] : (float)(double)kv[i + 1];
        }
    }

    public static class Catalog
    {
        public static readonly string[] Groups = { Lang.T("Лицо"), Lang.T("Глаза/брови"), Lang.T("Голова/тело"), Lang.T("Руки/ноги"), Lang.T("Одежда"), Lang.T("Фигура"), Lang.T("Уши/хвост"), Lang.T("Служебные") };
        public const int Service = 7;

        public static readonly Dictionary<string, ParamInfo> Info = new Dictionary<string, ParamInfo>();
        static void A(int g, string id, string name, string hint) { Info[id] = new ParamInfo(g, name, hint); }

        static Catalog()
        {
            // 0 face
            A(0, "ParamMouthOpen", Lang.T("Рот: открыт"), Lang.T("0 = закрыт, 1 = открыт; больше 1 — высунутый язык, меньше 0 — сжатые губы"));
            A(0, "ParamMouthForm", Lang.T("Рот: улыбка/грусть"), Lang.T("+1 = улыбка, -1 = уголки вниз"));
            A(0, "ParamToungeX", Lang.T("Язык: влево/вправо"), Lang.T("Работает, когда язык высунут (рот > 1)"));
            A(0, "ParamToungeY", Lang.T("Язык: вверх/вниз"), Lang.T("Работает, когда язык высунут (рот > 1)"));
            A(0, "ParamSaliva", Lang.T("Слюна"), Lang.T("0 = нет, 1 = есть"));
            A(0, "ParamBlush", Lang.T("Румянец"), Lang.T("0 = нет, 1 = лёгкий, 2 = сильный"));
            A(0, "ParamEnableThumbMouth", Lang.T("Палец у рта: вкл"), Lang.T("1 = палец у губ (кокетливый жест)"));
            A(0, "ParamThumbMouthX", Lang.T("Палец у рта: положение"), Lang.T("Сдвигает палец вдоль губ"));
            // 1 eyes / brows
            A(1, "ParamEyeOpen", Lang.T("Глаза: открыты"), Lang.T("0 = открыты, -0.4 = полуприкрыты (томный/сонный взгляд), -0.6 и ниже = закрыты"));
            A(1, "ParamEyesHappy", Lang.T("Глаза: счастливые (^^)"), Lang.T("-1 = глаза-дуги ^^ (закрыты от радости); плюс почти не виден"));
            A(1, "ParamEyeLShock", Lang.T("Левый глаз: шок/прищур"), Lang.T("+1 = широко раскрыт, -1 = зажмурен (подмигнуть)"));
            A(1, "ParamEyeRShock", Lang.T("Правый глаз: шок/прищур"), Lang.T("+1 = широко раскрыт, -1 = зажмурен (подмигнуть)"));
            A(1, "ParamIrisZoom", Lang.T("Радужка: размер"), Lang.T("+ = больше, - = меньше"));
            A(1, "ParamHeart", Lang.T("Сердечки в глазах"), Lang.T("0 = нет, 1 = сердечки"));
            A(1, "ParamEyeballLX", Lang.T("Левый зрачок: влево/вправо"), Lang.T("Направление взгляда"));
            A(1, "ParamEyeballLY", Lang.T("Левый зрачок: вверх/вниз"), Lang.T("Направление взгляда"));
            A(1, "ParamEyeballRX", Lang.T("Правый зрачок: влево/вправо"), Lang.T("Направление взгляда"));
            A(1, "ParamEyeballRY", Lang.T("Правый зрачок: вверх/вниз"), Lang.T("Направление взгляда"));
            A(1, "ParamBrowLY", Lang.T("Левая бровь: высота"), Lang.T("+ = поднята, - = опущена"));
            A(1, "ParamBrowRY", Lang.T("Правая бровь: высота"), Lang.T("+ = поднята, - = опущена"));
            A(1, "ParamBrowLRot", Lang.T("Левая бровь: наклон"), Lang.T("Угол брови"));
            A(1, "ParamBrowRRot", Lang.T("Правая бровь: наклон"), Lang.T("Угол брови"));
            A(1, "ParamBrowLEmote", Lang.T("Левая бровь: эмоция"), Lang.T("Форма брови. Брови почти скрыты чёлкой — эффект слабый"));
            A(1, "ParamBrowREmote", Lang.T("Правая бровь: эмоция"), Lang.T("Форма брови. Брови почти скрыты чёлкой — эффект слабый"));
            // 2 head / body
            A(2, "ParamHeadX", Lang.T("Голова: поворот"), Lang.T("Поворот головы влево/вправо (небольшой)"));
            A(2, "ParamHeadY", Lang.T("Голова: вверх/вниз"), Lang.T("+ = поднять подбородок, - = опустить"));
            A(2, "ParamHeadZ", Lang.T("Голова: наклон набок"), Lang.T("Наклон головы к плечу — самый заметный параметр позы"));
            A(2, "ParamBodyX", Lang.T("Тело: поворот"), Lang.T("Поворот корпуса — в этой сцене почти незаметен"));
            A(2, "ParamBodyY", Lang.T("Тело: вверх/вниз"), Lang.T("Наклон корпуса — в этой сцене почти незаметен"));
            A(2, "ParamBodyZ", Lang.T("Тело: наклон (осторожно!)"), Lang.T("Поворачивает ВСЮ фигуру — больше ±0.1 она «падает»"));
            A(2, "ParamChestX", Lang.T("Грудная клетка: сдвиг"), Lang.T("Сдвиг груди влево/вправо"));
            // 3 arms / legs
            A(3, "ParamArmLUp", Lang.T("Левая рука: поднять"), Lang.T("0 = опущена, 1 = поднята"));
            A(3, "ParamArmLRot", Lang.T("Левая рука: поворот"), Lang.T("Почти незаметен"));
            A(3, "ParamArmLGesture", Lang.T("Левая рука: жест"), Lang.T("При поднятой руке: 1 = палец вверх, 2 = ладонь (помахать), 3 = «коза»"));
            A(3, "ParamArmRUp", Lang.T("Правая рука: поднять"), Lang.T("0 = опущена, 1 = поднята"));
            A(3, "ParamArmRRot", Lang.T("Правая рука: поворот"), Lang.T("Почти незаметен"));
            A(3, "ParamArmRGesture", Lang.T("Правая рука: жест"), Lang.T("При поднятой руке: 1 = палец вверх, 2 = ладонь (помахать), 3 = «коза»"));
            A(3, "ParamLegL", Lang.T("Левая нога: в сторону"), Lang.T("+1 = отвести наружу, -1 = чуть внутрь (к другой ноге)"));
            A(3, "ParamLegR", Lang.T("Правая нога: в сторону"), Lang.T("-1 = отвести наружу, +1 = чуть внутрь (у правой ноги знак обратный!)"));
            // 4 clothes (driven by the game; locking them forces a state)
            A(4, "ParamShirtEnabled", Lang.T("Рубашка надета"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamBraEnabled", Lang.T("Лифчик надет"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamPantiesEnabled", Lang.T("Трусики надеты"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamSkirtEnabled", Lang.T("Юбка надета"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamHoodieEnabled", Lang.T("Худи надето"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamPantsEnabled", Lang.T("Штаны надеты"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamDress2Enabled", Lang.T("Платье надето"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamSkirtUp", Lang.T("Юбка приподнята"), Lang.T("0 = нет, 1 = да"));
            A(4, "ParamPantiesX", Lang.T("Трусики: сдвиг"), Lang.T("Сдвиг трусиков в сторону"));
            A(4, "ParamShoeLOn", Lang.T("Левая туфля надета"), Lang.T("Обычно задаёт сама игра"));
            A(4, "ParamShoeROn", Lang.T("Правая туфля надета"), Lang.T("Обычно задаёт сама игра"));
            // 5 body shape
            A(5, "ParamBoobSize", Lang.T("Размер груди"), Lang.T("- меньше / + больше"));
            A(5, "ParamAssSize", Lang.T("Размер попы"), Lang.T("- меньше / + больше"));
            A(5, "ParamThighSize", Lang.T("Бёдра"), Lang.T("- тоньше / + толще"));
            A(5, "ParamCalfSize", Lang.T("Икры"), Lang.T("- тоньше / + толще"));
            A(5, "ParamFootLength", Lang.T("Длина стопы"), Lang.T("- короче / + длиннее"));
            A(5, "ParamFootWidth", Lang.T("Ширина стопы"), Lang.T("- уже / + шире"));
            // 6 ears / tail
            A(6, "ParamEarL", Lang.T("Левое ухо"), Lang.T("Наклон уха"));
            A(6, "ParamEarR", Lang.T("Правое ухо"), Lang.T("Наклон уха"));
            A(6, "ParamEarsWiggle", Lang.T("Уши: подёргивание"), Lang.T("Физика ушей"));
            A(6, "ParamTailWiggle", Lang.T("Хвост: виляние"), Lang.T("Физика хвоста"));
            for (int i = 1; i <= 9; i++) A(6, "Param_Angle_Rotation_" + i + "_TailMain", Lang.T("Хвост: сегмент ") + i, Lang.T("Изгиб хвоста, ±45°"));
        }

        public static ParamInfo Get(string id)
        {
            ParamInfo p;
            if (Info.TryGetValue(id, out p)) return p;
            // everything unknown (physics, headpat, cuddle, blanket...) goes to "service"
            return new ParamInfo(Service, id.StartsWith("Param") ? id.Substring(5) : id, Lang.T("Служебный параметр игры (физика/взаимодействия). Обычно трогать не нужно."));
        }

        // Face parameters reset by every emotion preset; pose parameters reset by every pose preset.
        public static readonly string[] FaceSet = {
            "ParamMouthOpen","ParamMouthForm","ParamToungeX","ParamToungeY","ParamSaliva","ParamBlush","ParamEnableThumbMouth","ParamThumbMouthX",
            "ParamEyeOpen","ParamEyesHappy","ParamEyeLShock","ParamEyeRShock","ParamIrisZoom","ParamHeart",
            "ParamEyeballLX","ParamEyeballLY","ParamEyeballRX","ParamEyeballRY",
            "ParamBrowLY","ParamBrowRY","ParamBrowLRot","ParamBrowRRot","ParamBrowLEmote","ParamBrowREmote" };
        public static readonly string[] PoseSet = {
            "ParamHeadX","ParamHeadY","ParamHeadZ","ParamBodyX","ParamBodyY","ParamBodyZ","ParamChestX",
            "ParamArmLUp","ParamArmLRot","ParamArmLGesture","ParamArmRUp","ParamArmRRot","ParamArmRGesture","ParamLegL","ParamLegR" };

        public static readonly string[] KindNames = { Lang.T("Эмоция"), Lang.T("Поза"), Lang.T("Хвост"), Lang.T("Фигура"), Lang.T("Ноги") };
        public static readonly string[] TailSet = {
            "Param_Angle_Rotation_1_TailMain","Param_Angle_Rotation_2_TailMain","Param_Angle_Rotation_3_TailMain","Param_Angle_Rotation_4_TailMain","Param_Angle_Rotation_5_TailMain",
            "Param_Angle_Rotation_6_TailMain","Param_Angle_Rotation_7_TailMain","Param_Angle_Rotation_8_TailMain","Param_Angle_Rotation_9_TailMain" };
        public static readonly string[] FigureSet = { "ParamBoobSize","ParamAssSize","ParamThighSize","ParamCalfSize","ParamFootLength","ParamFootWidth" };
        public static readonly string[] LegSet = { "ParamLegL","ParamLegR" };
        public static string[] SetFor(int kind) { return kind == 0 ? FaceSet : kind == 1 ? PoseSet : kind == 2 ? TailSet : kind == 3 ? FigureSet : LegSet; }

        static object[] Tail(params int[] deg)
        {
            var kv = new object[18];
            for (int i = 0; i < 9; i++) { kv[2 * i] = TailSet[i]; kv[2 * i + 1] = deg[i]; }
            return kv;
        }

        public static readonly List<Preset> Presets = new List<Preset> {
            // ---- emotions (calibrated on screenshots of the interaction model) ----
            new Preset(Lang.T("Спокойная"), 0),
            new Preset(Lang.T("Улыбка"), 0, "ParamMouthForm", 1, "ParamMouthOpen", 0.25, "ParamBlush", 0.4),
            new Preset(Lang.T("Радость ^^"), 0, "ParamEyesHappy", -1, "ParamMouthForm", 1, "ParamMouthOpen", 0.6, "ParamBlush", 0.7),
            new Preset(Lang.T("Подмигивает"), 0, "ParamEyeLShock", -1, "ParamMouthForm", 1, "ParamMouthOpen", 0.2, "ParamBlush", 0.4),
            new Preset(Lang.T("Хитрая"), 0, "ParamEyeOpen", -0.4, "ParamMouthForm", 1, "ParamEyeballLX", 0.5, "ParamEyeballRX", 0.5, "ParamBlush", 0.3),
            new Preset(Lang.T("Смущение"), 0, "ParamBlush", 2, "ParamMouthForm", 0.3, "ParamEyeballLY", -0.6, "ParamEyeballRY", -0.6, "ParamEyeballLX", 0.5, "ParamEyeballRX", 0.5),
            new Preset(Lang.T("Удивление"), 0, "ParamEyeLShock", 1, "ParamEyeRShock", 1, "ParamMouthOpen", 0.8, "ParamBrowLY", 1, "ParamBrowRY", 1),
            new Preset(Lang.T("Злость"), 0, "ParamEyeLShock", -0.35, "ParamEyeRShock", -0.35, "ParamMouthForm", -1, "ParamMouthOpen", -1, "ParamBrowLEmote", 1, "ParamBrowREmote", 1, "ParamBrowLY", -0.6, "ParamBrowRY", -0.6),
            new Preset(Lang.T("Грусть"), 0, "ParamEyeOpen", -0.3, "ParamMouthForm", -1, "ParamEyeballLY", -0.6, "ParamEyeballRY", -0.6, "ParamBrowLEmote", -1, "ParamBrowREmote", -1),
            new Preset(Lang.T("Влюблённость"), 0, "ParamHeart", 1, "ParamBlush", 1.5, "ParamMouthForm", 0.8, "ParamMouthOpen", 0.2),
            new Preset(Lang.T("Сонная"), 0, "ParamEyeOpen", -0.4, "ParamMouthOpen", 0.1, "ParamBrowLY", -0.3, "ParamBrowRY", -0.3),
            new Preset(Lang.T("Глаза закрыты"), 0, "ParamEyeOpen", -1, "ParamMouthForm", 0.4),
            new Preset(Lang.T("Дразнится"), 0, "ParamMouthOpen", 1.85, "ParamToungeY", 0.3, "ParamEyeLShock", -1, "ParamMouthForm", 1, "ParamBlush", 0.5),
            new Preset(Lang.T("Шок"), 0, "ParamEyeLShock", 1, "ParamEyeRShock", 1, "ParamIrisZoom", -1, "ParamMouthOpen", 1, "ParamMouthForm", -0.5),
            // ---- poses ----
            new Preset(Lang.T("Прямо"), 1),
            new Preset(Lang.T("Голову набок"), 1, "ParamHeadZ", 0.8, "ParamHeadX", 0.25),
            new Preset(Lang.T("Набок (др.)"), 1, "ParamHeadZ", -0.8, "ParamHeadX", -0.25),
            new Preset(Lang.T("Подбородок вверх"), 1, "ParamHeadY", 1),
            new Preset(Lang.T("Голову вниз"), 1, "ParamHeadY", -1),
            new Preset(Lang.T("Отвернулась"), 1, "ParamHeadX", 1, "ParamHeadZ", 0.2),
            new Preset(Lang.T("Машет рукой"), 1, "ParamArmRUp", 1, "ParamArmRGesture", 2, "ParamHeadZ", 0.3),
            new Preset(Lang.T("Машет обеими"), 1, "ParamArmLUp", 1, "ParamArmRUp", 1, "ParamArmLGesture", 2, "ParamArmRGesture", 2),
            new Preset(Lang.T("Коза (рок)"), 1, "ParamArmRUp", 1, "ParamArmRGesture", 3, "ParamHeadZ", -0.3),
            new Preset(Lang.T("Указывает вверх"), 1, "ParamArmRUp", 1, "ParamArmRGesture", 1),
            new Preset(Lang.T("Руки вверх"), 1, "ParamArmLUp", 1, "ParamArmRUp", 1),
            new Preset(Lang.T("Бедро влево"), 1, "ParamBodyZ", 0.025, "ParamLegL", 0.44, "ParamLegR", 0.92, "ParamChestX", 0.8, "ParamHeadZ", -0.45, "ParamBodyX", 0.6),
            new Preset(Lang.T("Бедро вправо"), 1, "ParamBodyZ", -0.025, "ParamLegL", -1, "ParamLegR", -0.44, "ParamChestX", -0.8, "ParamHeadZ", 0.45, "ParamBodyX", -0.6),
            new Preset(Lang.T("Кокетливо"), 1, "ParamBodyZ", 0.025, "ParamLegL", 0.44, "ParamLegR", 0.92, "ParamChestX", 1, "ParamHeadZ", 0.7, "ParamHeadY", -0.3, "ParamHeadX", 0.4),
            new Preset(Lang.T("Потягивается"), 1, "ParamArmLUp", 1, "ParamArmRUp", 1, "ParamArmLGesture", 2, "ParamArmRGesture", 2, "ParamHeadY", 0.9, "ParamBodyY", 1, "ParamHeadZ", 0.2),
            new Preset(Lang.T("Изгиб S"), 1, "ParamBodyZ", -0.025, "ParamLegL", -1, "ParamLegR", -0.44, "ParamChestX", 1, "ParamHeadZ", -0.7, "ParamBodyX", 1),
            new Preset(Lang.T("Падает :D"), 1, "ParamBodyZ", 0.7, "ParamHeadZ", -0.4),
            // ---- tail shapes (9 segments, degrees) ----
            new Preset(Lang.T("Прямой"), 2, Tail(0, 0, 0, 0, 0, 0, 0, 0, 0)),
            new Preset(Lang.T("Крючок"), 2, Tail(0, 0, 0, 0, 10, 30, 45, 45, 45)),
            new Preset(Lang.T("Знак «?»"), 2, Tail(-10, -10, -5, 0, 25, 45, 45, 45, 45)),
            new Preset(Lang.T("Колечко"), 2, Tail(15, 40, 45, 45, 45, 45, 45, 45, 45)),
            new Preset(Lang.T("Змейка S"), 2, Tail(30, 30, 30, 15, -15, -30, -30, -30, -30)),
            new Preset(Lang.T("Волна"), 2, Tail(25, -25, 25, -25, 25, -25, 25, -25, 25)),
            new Preset(Lang.T("Трубой вверх"), 2, Tail(-45, -30, -10, 0, 0, 0, 0, 0, 0)),
            new Preset(Lang.T("Опущен"), 2, Tail(45, 20, 5, 0, 0, 0, 0, 0, 0)),
            // ---- figure ----
            new Preset(Lang.T("Как в игре"), 3),
            new Preset(Lang.T("Миниатюрная"), 3, "ParamBoobSize", -1, "ParamAssSize", -0.7, "ParamThighSize", -0.7, "ParamCalfSize", -0.5, "ParamFootLength", -0.5),
            new Preset(Lang.T("Пышная"), 3, "ParamBoobSize", 1, "ParamAssSize", 1, "ParamThighSize", 1, "ParamCalfSize", 0.5),
            new Preset(Lang.T("Песочные часы"), 3, "ParamBoobSize", 0.7, "ParamAssSize", 0.8, "ParamThighSize", 0.4),
            new Preset(Lang.T("Спортивная"), 3, "ParamBoobSize", -0.3, "ParamThighSize", 0.5, "ParamCalfSize", 0.8),
            // ---- legs (only visible in short clothes) ----
            new Preset(Lang.T("Ноги прямо"), 4),
            new Preset(Lang.T("Чуть шире"), 4, "ParamLegL", 0.45, "ParamLegR", -0.45),
            new Preset(Lang.T("Широко врозь"), 4, "ParamLegL", 1, "ParamLegR", -1),
            new Preset(Lang.T("Ноги вместе"), 4, "ParamLegL", -1, "ParamLegR", 1),
            new Preset(Lang.T("Левую в сторону"), 4, "ParamLegL", 1, "ParamLegR", 0.3),
            new Preset(Lang.T("Правую в сторону"), 4, "ParamLegR", -1, "ParamLegL", -0.3),
            new Preset(Lang.T("Вес на левую"), 4, "ParamLegL", 0.6, "ParamLegR", 0.6, "ParamBodyX", -0.5, "ParamHeadZ", 0.25),
            new Preset(Lang.T("Вес на правую"), 4, "ParamLegL", -0.6, "ParamLegR", -0.6, "ParamBodyX", 0.5, "ParamHeadZ", -0.25),
        };
    }
}
