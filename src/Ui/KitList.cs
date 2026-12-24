using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador.Ui
{
    /// <summary>
    /// Lista con desplazamiento: muestra un número fijo de filas y se mueve para que la fila
    /// seleccionada siempre se vea (teclado/mando). También responde a la rueda del ratón.
    /// </summary>
    internal sealed class KitList : MonoBehaviour, IScrollHandler
    {
        RectTransform viewport, content;
        float rowHeight;
        Text empty;

        internal RectTransform Content => content;
        internal readonly List<KitRow> Rows = new List<KitRow>();

        internal static KitList Create(Transform parent, string name, float width, int visibleRows, float rowHeight = 30f)
        {
            var vp = KitScreen.Section(parent, name, width, visibleRows * rowHeight, false);
            Object.Destroy(vp.GetComponent<VerticalLayoutGroup>());
            vp.gameObject.AddComponent<RectMask2D>();
            var hit = vp.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);

            var c = KitScreen.Section(vp, "Contenido", width, 0f, false);
            var fitter = c.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var v = c.GetComponent<VerticalLayoutGroup>();
            v.childControlHeight = true;

            var l = vp.gameObject.AddComponent<KitList>();
            l.viewport = vp; l.content = c; l.rowHeight = rowHeight;
            return l;
        }

        /// <summary>Texto que se muestra cuando la lista está vacía.</summary>
        internal void SetEmptyText(string text)
        {
            if (!empty) empty = Kit.Text(viewport, Kit.TextKind.Info, text, "Vacío");
            empty.text = text;
            var rt = empty.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(viewport.rect.width, rowHeight);
            empty.alignment = TextAnchor.MiddleLeft;
        }

        /// <summary>Ajusta el número de filas (reutiliza las existentes).</summary>
        internal void Resize(int count, bool selectable)
        {
            while (Rows.Count < count) Rows.Add(KitRow.Create(content, selectable));
            for (int i = 0; i < Rows.Count; i++) Rows[i].gameObject.SetActive(i < count);
            if (empty) empty.gameObject.SetActive(count == 0);
            ClampScroll();
        }

        internal void EnsureVisible(RectTransform row)
        {
            if (!row || !row.IsChildOf(content)) return;
            float top = -row.anchoredPosition.y - row.rect.height * (1f - row.pivot.y);
            float bottom = top + row.rect.height;
            float y = content.anchoredPosition.y;
            float h = viewport.rect.height;
            if (top < y) y = top;
            else if (bottom > y + h) y = bottom - h;
            SetScroll(y);
        }

        public void OnScroll(PointerEventData e) => SetScroll(content.anchoredPosition.y - e.scrollDelta.y * rowHeight);

        void SetScroll(float y)
        {
            float max = Mathf.Max(0f, LayoutUtility.GetPreferredHeight(content) - viewport.rect.height);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Clamp(y, 0f, max));
        }

        void ClampScroll() => SetScroll(content.anchoredPosition.y);
    }
}
