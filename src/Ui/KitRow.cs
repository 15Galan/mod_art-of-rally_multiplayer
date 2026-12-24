using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador.Ui
{
    /// <summary>
    /// Fila de lista clonada de las entradas de clasificación del juego
    /// (posición · nombre · detalle · tiempo · diferencia). Puede ser seleccionable,
    /// con una acción al pulsarla (p. ej. invitar o expulsar).
    /// </summary>
    internal sealed class KitRow : Selectable, ISubmitHandler, IPointerClickHandler
    {
        Text rank, nameText, detail, time, extra;
        Text[] texts;
        bool selected;

        internal Action Submitted;

        internal static KitRow Create(Transform parent, bool selectable)
        {
            var go = Kit.Clone(Kit.RowTemplate, parent, "Fila");
            var r = go.AddComponent<KitRow>();
            r.Bind();
            r.transition = Transition.None;
            r.navigation = new Navigation { mode = Navigation.Mode.None };
            r.interactable = selectable;
            Kit.Size(go, -1f, 30f);
            return r;
        }

        void Bind()
        {
            if (texts != null) return;
            rank = Part("Rank"); nameText = Part("Name"); detail = Part("Car"); time = Part("Time"); extra = Part("TimeGap");
            texts = new[] { rank, nameText, detail, time, extra };
            foreach (var img in new[] { "Ghost", "Platform", "Country" })
            {
                var t = transform.Find(img);
                if (t) t.gameObject.SetActive(false);
            }
            var cg = extra ? extra.GetComponent<CanvasGroup>() : null;
            if (cg) cg.alpha = 1f;
            foreach (var t in texts) if (t) t.raycastTarget = false;
            if (!GetComponent<Graphic>())
            {
                var hit = gameObject.AddComponent<Image>();
                hit.color = new Color(0f, 0f, 0f, 0f);
            }
        }

        Text Part(string n)
        {
            var t = transform.Find(n);
            return t ? t.GetComponent<Text>() : null;
        }

        /// <summary>
        /// Anchos de las columnas (posición, nombre, detalle, tiempo, diferencia); 0 oculta la columna.
        /// </summary>
        internal void SetWidths(float rankW, float nameW, float detailW, float timeW, float extraW)
        {
            Bind();
            float[] w = { rankW, nameW, detailW, timeW, extraW };
            float total = 0f;
            var h = GetComponent<HorizontalLayoutGroup>();
            for (int i = 0; i < texts.Length; i++)
            {
                if (!texts[i]) continue;
                texts[i].gameObject.SetActive(w[i] > 0f);
                if (w[i] <= 0f) continue;
                // StyleRectSize volvería a poner el ancho original al cambiar la escala de interfaz.
                var srs = texts[i].GetComponent<StyleRectSize>();
                if (srs) Destroy(srs);
                var rt = texts[i].rectTransform;
                rt.sizeDelta = new Vector2(w[i], rt.sizeDelta.y);
                Kit.Size(texts[i].gameObject, w[i]);
                total += w[i] + (h ? h.spacing : 0f);
            }
            var self = (RectTransform)transform;
            self.sizeDelta = new Vector2(total, self.sizeDelta.y);
        }

        /// <summary>Rellena las columnas; null deja la columna vacía. Los textos largos se acortan con «…».</summary>
        internal void Set(string rankText, string nameStr, string detailText = null, string timeText = null, string extraText = null)
        {
            Bind();
            Put(rank, rankText);
            Put(this.nameText, nameStr);
            Put(detail, detailText);
            Put(time, timeText);
            Put(extra, extraText);
            Refresh();
        }

        static void Put(Text t, string s)
        {
            if (!t) return;
            float w = t.rectTransform.rect.width;
            var le = t.GetComponent<LayoutElement>();
            if (le && le.preferredWidth > 0f) w = le.preferredWidth;
            t.text = Fit(t, s ?? "", w);
        }

        /// <summary>Acorta el texto con «…» para que quepa en el ancho dado.</summary>
        internal static string Fit(Text t, string s, float width)
        {
            if (string.IsNullOrEmpty(s) || width <= 0f) return s;
            var gen = t.cachedTextGeneratorForLayout;
            var settings = t.GetGenerationSettings(Vector2.zero);
            float Width(string x) => gen.GetPreferredWidth(x, settings) / t.pixelsPerUnit;
            if (Width(s) <= width) return s;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Width(s.Substring(0, mid) + "…") <= width) lo = mid; else hi = mid - 1;
            }
            return s.Substring(0, lo).TrimEnd() + "…";
        }

        /// <summary>Resalta la fila (p. ej. el piloto local) sin necesidad de seleccionarla.</summary>
        internal bool Highlight { get; set; }

        internal void Refresh()
        {
            Bind();
            Color c = selected || Highlight ? Kit.Selected : Kit.Deselected;
            foreach (var t in texts) if (t) t.color = c;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            StyleManager.onDarkModeChanged += OnDarkMode;
            if (texts != null) Refresh();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            StyleManager.onDarkModeChanged -= OnDarkMode;
        }

        void OnDarkMode(bool _) => Refresh();

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            selected = true;
            AudioController.Play("click_natural");
            Refresh();
            GetComponentInParent<KitList>()?.EnsureVisible((RectTransform)transform);
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            base.OnDeselect(eventData);
            selected = false;
            Refresh();
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (IsInteractable() && EventSystem.current) EventSystem.current.SetSelectedGameObject(gameObject);
        }

        public void OnSubmit(BaseEventData eventData) => Press();

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) Press();
        }

        void Press()
        {
            if (!IsInteractable() || Submitted == null) return;
            AudioController.Play("chime_dim");
            Submitted();
        }
    }
}
