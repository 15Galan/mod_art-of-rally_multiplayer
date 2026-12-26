using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer.Ui
{
    /// <summary>
    /// Pantalla del mod: un Panel del juego (entra en su pila, con su fundido, su botón «atrás»
    /// y su memoria de la última selección) con el título y la columna de contenido en las mismas
    /// posiciones que los menús del juego.
    /// </summary>
    internal sealed class KitScreen : MonoBehaviour
    {
        internal Panel Panel { get; private set; }
        internal CanvasGroup Group { get; private set; }
        internal Text Title { get; private set; }
        /// <summary>Columna principal (como la ButtonList de los menús del juego).</summary>
        internal RectTransform Column { get; private set; }

        internal Action Pushed, Popped;

        /// <summary>Ancho de la columna principal; la parte derecha queda libre para la escena 3D.</summary>
        internal const float ColumnWidth = 1200f;

        /// <param name="parent">Dónde colgarla; por defecto, junto a los paneles del menú principal.</param>
        internal static KitScreen Create(string name, string title, Transform parent = null)
        {
            var pm = Kit.Panels;
            if (!parent) parent = pm.TimeAttackPanel ? pm.TimeAttackPanel.transform.parent : pm.MainPanel.transform.parent;
            var go = new GameObject(name, typeof(RectTransform));
            go.SetActive(false);
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;

            var s = go.AddComponent<KitScreen>();
            s.Group = go.AddComponent<CanvasGroup>();
            s.Group.alpha = 0f;
            s.Group.interactable = s.Group.blocksRaycasts = false;
            // El lienzo del juego no tiene GraphicRaycaster (sus menús apenas usan el ratón):
            // la pantalla lleva el suyo para que funcionen los clics.
            go.AddComponent<Canvas>();
            go.AddComponent<GraphicRaycaster>();
            // Capa invisible que impide hacer clic en el menú que queda detrás.
            var blocker = go.AddComponent<Image>();
            blocker.color = new Color(0f, 0f, 0f, 0f);
            var panel = go.AddComponent<Panel>();
            panel.OnPanelPushedEvent = new UnityEvent();
            panel.OnPanelPoppedEvent = new UnityEvent();
            panel.OnPanelPushedEvent.AddListener(() => s.Pushed?.Invoke());
            panel.OnPanelPoppedEvent.AddListener(() => s.Popped?.Invoke());
            panel.StageBackground = Panel.STAGE_BACKGROUND.NONE;
            s.Panel = panel;

            // El título conserva la posición de la plantilla (arriba a la izquierda).
            s.Title = Kit.Text(rt, Kit.TextKind.Title, title, "TextTitle");

            var col = new GameObject("Column", typeof(RectTransform));
            s.Column = (RectTransform)col.transform;
            s.Column.SetParent(rt, false);
            s.Column.anchorMin = s.Column.anchorMax = new Vector2(0f, 0.5f);
            s.Column.pivot = new Vector2(0f, 1f);
            s.Column.anchoredPosition = new Vector2(145f, 290f);
            s.Column.sizeDelta = new Vector2(ColumnWidth, 800f);
            Stack(col, 0f);

            go.SetActive(true);
            return s;
        }

        /// <summary>Apila los hijos en vertical respetando el tamaño de cada uno.</summary>
        internal static VerticalLayoutGroup Stack(GameObject go, float spacing)
        {
            var v = go.GetComponent<VerticalLayoutGroup>() ?? go.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = v.childControlHeight = false;
            v.childForceExpandWidth = v.childForceExpandHeight = false;
            v.childAlignment = TextAnchor.UpperLeft;
            v.spacing = spacing;
            return v;
        }

        /// <summary>Grupo vacío dentro de la columna (para secciones, filas de botones, etc.).</summary>
        internal static RectTransform Section(Transform parent, string name, float width, float height, bool horizontal, float spacing = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            if (horizontal)
            {
                var h = go.AddComponent<HorizontalLayoutGroup>();
                h.childControlWidth = h.childControlHeight = false;
                h.childForceExpandWidth = h.childForceExpandHeight = false;
                h.childAlignment = TextAnchor.MiddleLeft;
                h.spacing = spacing;
            }
            else Stack(go, spacing);
            return rt;
        }

        /// <summary>Hueco vertical.</summary>
        internal static void Space(Transform parent, float height)
        {
            var go = new GameObject("Spacer", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(10f, height);
        }

        internal bool IsTop
        {
            get
            {
                var pm = Kit.Panels;
                return pm && Panel && !pm.IsPanelStackEmpty() && pm.Peek() == Panel;
            }
        }

        internal bool InStack
        {
            get
            {
                var pm = Kit.Panels;
                return pm && Panel && Panel.gameObject.activeInHierarchy && (IsTop || Group.alpha > 0.01f);
            }
        }

        /// <summary>Abre la pantalla encima de la actual.</summary>
        internal void Push(GameObject firstSelected)
        {
            Panel.FirstSelected = firstSelected;
            Kit.Panels.AddPanelAddToHistory(Panel);
        }

        /// <summary>Cierra la pantalla si es la de arriba (como el botón «atrás»).</summary>
        internal void Close()
        {
            if (IsTop) Kit.Panels.GoBack();
        }

        void Update()
        {
            bool top = IsTop;
            if (Group.blocksRaycasts != top) Group.blocksRaycasts = Group.interactable = top;
            if (!top) return;
            // Si lo seleccionado desaparece (listas que cambian), se recupera la selección.
            var es = EventSystem.current;
            if (!es) return;
            var sel = es.currentSelectedGameObject;
            // También si lo seleccionado es de otra pantalla: al volver atrás el juego restaura la
            // «última selección» del panel, que puede ser un botón de una pantalla ya cerrada.
            if (sel && sel.activeInHierarchy && sel.transform.IsChildOf(transform)) return;
            var first = FirstSelectable();
            if (first) es.SetSelectedGameObject(first.gameObject);
        }

        Selectable FirstSelectable()
        {
            if (Panel.FirstSelected && Panel.FirstSelected.activeInHierarchy)
            {
                var s = Panel.FirstSelected.GetComponent<Selectable>();
                if (s && s.interactable) return s;
            }
            foreach (var s in GetComponentsInChildren<Selectable>())
                if (s.interactable) return s;
            return null;
        }

        // ------------------------------------------------------------ navegación

        /// <summary>Encadena arriba/abajo en el orden dado, saltando los que no se pueden usar.
        /// Cuenta si cada uno está desactivado, no si su pantalla está arriba (una pantalla tapada
        /// no es interactiva y se quedaría sin navegación).</summary>
        internal static void LinkVertical(IList<Selectable> items, bool wrap = false)
        {
            var live = new List<Selectable>();
            foreach (var s in items) if (s && s.gameObject.activeInHierarchy && s.interactable) live.Add(s);
            for (int i = 0; i < live.Count; i++)
            {
                var nav = live[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = i > 0 ? live[i - 1] : wrap ? live[live.Count - 1] : null;
                nav.selectOnDown = i < live.Count - 1 ? live[i + 1] : wrap ? live[0] : null;
                live[i].navigation = nav;
            }
        }

        /// <summary>Hace que izquierda/derecha salte entre dos columnas (p. ej. pilotos ↔ amigos).</summary>
        internal static void LinkColumns(IList<Selectable> leftColumn, IList<Selectable> rightColumn)
        {
            var l = Alive(leftColumn);
            var r = Alive(rightColumn);
            if (l.Count == 0 || r.Count == 0) return;
            for (int i = 0; i < l.Count; i++)
            {
                if (l[i] is KitSelector) continue; // izquierda/derecha cambia el valor
                var nav = l[i].navigation; nav.mode = Navigation.Mode.Explicit;
                nav.selectOnRight = r[Mathf.Min(i, r.Count - 1)];
                l[i].navigation = nav;
            }
            for (int i = 0; i < r.Count; i++)
            {
                if (r[i] is KitSelector) continue;
                var nav = r[i].navigation; nav.mode = Navigation.Mode.Explicit;
                nav.selectOnLeft = l[Mathf.Min(i, l.Count - 1)];
                r[i].navigation = nav;
            }
        }

        static List<Selectable> Alive(IList<Selectable> items)
        {
            var list = new List<Selectable>();
            foreach (var s in items) if (s && s.gameObject.activeInHierarchy && s.interactable) list.Add(s);
            return list;
        }
    }
}
