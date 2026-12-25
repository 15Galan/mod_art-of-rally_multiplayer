using System;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador.Ui
{
    /// <summary>
    /// Kit de interfaz: clona piezas reales del menú del juego (textos, botones, selectores
    /// y filas) y les quita la lógica del juego, dejando solo lo visual y los
    /// componentes Style* que aplican el modo oscuro y la escala de interfaz.
    /// </summary>
    internal static class Kit
    {
        // Rutas dentro del prefab "Prefabs/UI" del juego (bajo el PanelManager).
        const string TitlePath = "Time Attack/TextTitle";
        const string SelectorPath = "Time Attack/HorizontalLayout/ButtonList/Area (Selectable)";
        const string RowPath = "Time Attack/Results/Entry1";
        const string InfoPath = "Time Attack/LeaderboardsOfflineText";
        const string BodyPath = "Choose Car/Specs/History";
        const string ButtonPath = "Race/VerticalLayoutGroup/Career (Button)";
        const string StageCardPath = "Time Attack/HorizontalLayout/StageInfo";
        const string SpecsPath = "Choose Car/Specs";
        const string HeaderPath = "ExitGame/PanelConfirmation/Header1";

        static PanelManager panels;
        static Transform holder;     // contenedor inactivo donde se preparan los clones
        static GameObject title, selector, row, info, body, button, header, stageCard, specs;

        internal static PanelManager Panels => panels;
        internal static bool Ready => panels && title && selector && row && button;

        /// <summary>Localiza las plantillas. Devuelve false si el menú aún no está listo.</summary>
        internal static bool Init(PanelManager pm)
        {
            if (Ready && pm == panels) return true;
            panels = pm;
            if (!pm) return false;
            var root = pm.transform;
            title = Find(root, TitlePath);
            selector = Find(root, SelectorPath);
            row = Find(root, RowPath);
            info = Find(root, InfoPath);
            body = Find(root, BodyPath);
            button = Find(root, ButtonPath);
            header = Find(root, HeaderPath);
            stageCard = Find(root, StageCardPath);
            specs = Find(root, SpecsPath);
            if (!holder)
            {
                var go = new GameObject("MP kit holder");
                go.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(go);
                holder = go.transform;
            }
            if (!Ready) Plugin.Log.LogWarning("Kit de interfaz: faltan plantillas del menú del juego.");
            return Ready;
        }

        static GameObject Find(Transform root, string path)
        {
            // La ruta es relativa a algún descendiente directo o indirecto del PanelManager.
            string first = path.Split('/')[0];
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != first) continue;
                var hit = path.Contains("/") ? t.Find(path.Substring(first.Length + 1)) : t;
                if (hit) return hit.gameObject;
            }
            Plugin.Log.LogWarning("Plantilla no encontrada: " + path);
            return null;
        }

        /// <summary>
        /// Clona una plantilla dentro de parent. Se instancia en un contenedor inactivo para que no
        /// se ejecute ningún Awake del juego, se limpia y después se mueve a su sitio.
        /// </summary>
        internal static GameObject Clone(GameObject template, Transform parent, string name, params Type[] keep)
        {
            if (!template) throw new InvalidOperationException("Plantilla de interfaz no disponible: " + name);
            var go = UnityEngine.Object.Instantiate(template, holder, false);
            go.name = name;
            go.SetActive(true);
            Strip(go, keep);
            go.transform.SetParent(parent, false);
            return go;
        }

        /// <summary>Quita los scripts del juego excepto los de estilo (modo oscuro / escala) y los indicados en keep.</summary>
        static void Strip(GameObject go, Type[] keep)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool any = false;
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null || Keep(mb) || Array.IndexOf(keep, mb.GetType()) >= 0) continue;
                    UnityEngine.Object.DestroyImmediate(mb);
                    any = true;
                }
                if (!any) break;
            }
        }

        static bool Keep(MonoBehaviour mb)
        {
            if (mb is StyleObject) return true;
            string asm = mb.GetType().Assembly.GetName().Name;
            return asm.StartsWith("UnityEngine", StringComparison.Ordinal);
        }

        // ------------------------------------------------------------ piezas sueltas

        internal static GameObject TitleTemplate => title;
        internal static GameObject SelectorTemplate => selector;
        internal static GameObject RowTemplate => row;
        internal static GameObject ButtonTemplate => button;
        internal static GameObject StageCardTemplate => stageCard;
        internal static GameObject SpecsTemplate => specs;

        /// <summary>Tipos de texto disponibles, cada uno clonado de un texto real del juego.</summary>
        internal enum TextKind { Title, Header, Body, Info }

        internal static Text Text(Transform parent, TextKind kind, string text, string name = null)
        {
            var template = kind == TextKind.Title ? title
                         : kind == TextKind.Header ? (header ? header : title)
                         : kind == TextKind.Body ? (body ? body : info)
                         : (info ? info : body);
            var go = Clone(template, parent, name ?? ("Texto " + kind));
            var t = go.GetComponent<Text>();
            t.text = text;
            return t;
        }

        /// <summary>Ancho/alto preferido para un hijo de un LayoutGroup.</summary>
        internal static LayoutElement Size(GameObject go, float width = -1f, float height = -1f, float flexibleWidth = -1f)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (width >= 0f) le.preferredWidth = width;
            if (height >= 0f) { le.preferredHeight = height; le.minHeight = height; }
            if (flexibleWidth >= 0f) le.flexibleWidth = flexibleWidth;
            return le;
        }

        internal static Color Selected => ColorsConstants.HueColourValue(ColorsConstants.HueColorNames.Selected_Color);
        internal static Color Deselected => ColorsConstants.HueColourValue(ColorsConstants.HueColorNames.DeSelected_Color);
        /// <summary>
        /// Opción no disponible. En el tema claro, el del juego (negro al 50 %). En el oscuro el del juego
        /// es blanco al 50 %, que sobre el fondo azulado apenas se distingue: se usa el gris opaco #808080
        /// de la paleta oscura del juego.
        /// </summary>
        internal static Color Disabled => PlayerPrefs.GetInt("SETTINGS_DARK_MODE") == 1
            ? ColorsConstants.HueColourValue(ColorsConstants.HueColorNames.Repair_Blips_DeSelected)
            : ColorsConstants.HueColourValue(ColorsConstants.HueColorNames.Disabled_Color);
    }
}
