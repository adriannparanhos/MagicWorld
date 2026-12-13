using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MagicWorld.Menu
{
    /// <summary>
    /// Helpers de UI estilo Fantasia Anime / Grimório Arcano:
    /// Sprites 9-slice procedurais com cantos chanfrados, borda dupla dourada/ciano,
    /// tipografia TMP grande e nítida, e ArcaneButtonFeedback em todos os botões.
    /// </summary>
    public static class MenuUIHelpers
    {
        // Paleta Anime Arcana (Azul-índigo / Obsidiana + Dourado + Ciano)
        public static readonly Color PanelBg = new Color(0.043f, 0.063f, 0.125f, 0.89f);      // #0B1020
        public static readonly Color PanelBgDeep = new Color(0.031f, 0.047f, 0.098f, 0.94f);  // #080C19
        public static readonly Color CardBg = new Color(0.082f, 0.114f, 0.204f, 0.92f);       // #151D34
        public static readonly Color CyanBorder = new Color(0.220f, 0.910f, 1.000f, 1.00f);   // #38E8FF
        public static readonly Color GoldAccent = new Color(0.902f, 0.722f, 0.361f, 1.00f);   // #E6B85C
        public static readonly Color SoftText = new Color(0.78f, 0.86f, 0.96f, 0.95f);

        public static readonly Color BtnNormal = new Color(0.095f, 0.135f, 0.245f, 0.96f);
        public static readonly Color BtnActive = new Color(0.115f, 0.435f, 0.680f, 1.00f);
        public static readonly Color BtnPrimary = new Color(0.110f, 0.520f, 0.410f, 1.00f);
        public static readonly Color BtnDanger = new Color(0.560f, 0.155f, 0.215f, 1.00f);
        public static readonly Color TabInactive = new Color(0.075f, 0.105f, 0.195f, 0.95f);
        public static readonly Color TabActive = new Color(0.150f, 0.380f, 0.620f, 1.00f);

        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();
        private static Material _sharedTmpOutlineMat;

        private static Material GetCrispTmpMaterial(TMP_FontAsset font)
        {
            if (font == null || font.material == null) return null;
            if (_sharedTmpOutlineMat == null || _sharedTmpOutlineMat.shader != font.material.shader)
            {
                _sharedTmpOutlineMat = new Material(font.material);
                _sharedTmpOutlineMat.name = "ArcaneMenu_TMP_Crisp";
                if (_sharedTmpOutlineMat.HasProperty(ShaderUtilities.ID_OutlineWidth))
                {
                    _sharedTmpOutlineMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.10f);
                    _sharedTmpOutlineMat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.02f, 0.03f, 0.07f, 0.95f));
                }
                if (_sharedTmpOutlineMat.HasProperty(ShaderUtilities.ID_UnderlayColor))
                {
                    _sharedTmpOutlineMat.EnableKeyword("UNDERLAY_ON");
                    _sharedTmpOutlineMat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.65f));
                    _sharedTmpOutlineMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.6f);
                    _sharedTmpOutlineMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.8f);
                    _sharedTmpOutlineMat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.1f);
                    _sharedTmpOutlineMat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.25f);
                }
            }
            return _sharedTmpOutlineMat;
        }

        public static Sprite GetPanelFrameSprite(Color fillCol, Color borderCol, bool cornerOrnaments = true)
        {
            string key = $"panel_{ColorUtility.ToHtmlStringRGBA(fillCol)}_{ColorUtility.ToHtmlStringRGBA(borderCol)}_{cornerOrnaments}";
            if (SpriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            const int size = 64;
            const int chamfer = 10;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color innerBorder = new Color(borderCol.r, borderCol.g, borderCol.b, borderCol.a * 0.38f);
            Color clear = new Color(0f, 0f, 0f, 0f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    int diag = dx + dy;

                    if (diag < chamfer)
                    {
                        tex.SetPixel(x, y, clear);
                        continue;
                    }

                    bool onOuterEdge = dx < 2 || dy < 2 || diag < chamfer + 2;
                    if (onOuterEdge)
                    {
                        tex.SetPixel(x, y, borderCol);
                        continue;
                    }

                    // Linha interna fina (borda dupla de grimório)
                    bool onInnerLine = (dx == 5 && dy >= 5) || (dy == 5 && dx >= 5) || (diag == chamfer + 6 && dx >= 5 && dy >= 5);
                    if (onInnerLine)
                    {
                        tex.SetPixel(x, y, innerBorder);
                        continue;
                    }

                    // Detalhe ornamental (losango/ponto dourado/ciano nos cantos)
                    if (cornerOrnaments)
                    {
                        int cdx = Mathf.Abs(dx - 9);
                        int cdy = Mathf.Abs(dy - 9);
                        if (cdx + cdy <= 2)
                        {
                            tex.SetPixel(x, y, borderCol);
                            continue;
                        }
                    }

                    tex.SetPixel(x, y, fillCol);
                }
            }

            tex.Apply();
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
            SpriteCache[key] = sp;
            return sp;
        }

        public static Sprite GetButtonFrameSprite(Color borderCol, int chamfer = 6)
        {
            string key = $"btn_{ColorUtility.ToHtmlStringRGBA(borderCol)}_{chamfer}";
            if (SpriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            const int size = 48;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color white = Color.white;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    int diag = dx + dy;

                    if (diag < chamfer)
                    {
                        tex.SetPixel(x, y, clear);
                        continue;
                    }

                    bool onEdge = dx < 2 || dy < 2 || diag < chamfer + 2;
                    if (onEdge)
                    {
                        // Borda neutra clara que se multiplica pela cor do Image ou destaca sutilmente
                        tex.SetPixel(x, y, Color.Lerp(white, borderCol, 0.65f));
                        continue;
                    }

                    // Leve gradiente vertical no fundo branco (para tintar via Image.color)
                    float v = (float)y / (size - 1);
                    float shade = Mathf.Lerp(0.84f, 1.0f, v);
                    tex.SetPixel(x, y, new Color(shade, shade, shade, 1f));
                }
            }

            tex.Apply();
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(12, 12, 12, 12));
            SpriteCache[key] = sp;
            return sp;
        }

        public static Sprite GetBorderOverlaySprite(int chamfer = 6, int thickness = 2)
        {
            string key = $"overlay_{chamfer}_{thickness}";
            if (SpriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            const int size = 48;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    int diag = dx + dy;

                    if (diag < chamfer)
                    {
                        tex.SetPixel(x, y, clear);
                        continue;
                    }

                    bool onEdge = dx < thickness || dy < thickness || diag < chamfer + thickness;
                    tex.SetPixel(x, y, onEdge ? Color.white : clear);
                }
            }

            tex.Apply();
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(12, 12, 12, 12));
            SpriteCache[key] = sp;
            return sp;
        }

        public static GameObject CreateBorderedPanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color bgCol, Color borderCol, bool cornerOrnaments = true)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = go.AddComponent<Image>();
            img.sprite = GetPanelFrameSprite(bgCol, borderCol, cornerOrnaments);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            return go;
        }

        public static GameObject CreateArcaneDivider(Transform parent, Color accentColor, float height = 18f)
        {
            GameObject row = CreateRow(parent, height, 10f);
            HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childForceExpandWidth = false;

            CreateDividerLine(row.transform, accentColor);
            TMP_Text rune = CreateLabel(row.transform, "*", 18f, accentColor, TextAlignmentOptions.Center, FontStyles.Bold, height);
            LayoutElement runeLe = rune.GetComponent<LayoutElement>();
            runeLe.preferredWidth = 22f;
            runeLe.minWidth = 22f;
            runeLe.flexibleWidth = 0f;
            CreateDividerLine(row.transform, accentColor);
            return row;
        }

        private static void CreateDividerLine(Transform parent, Color accentColor)
        {
            GameObject holder = new GameObject("LineHolder", typeof(RectTransform));
            holder.transform.SetParent(parent, false);
            LayoutElement le = holder.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredHeight = 2f;

            GameObject line = new GameObject("Line", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(holder.transform, false);
            RectTransform rt = line.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(0f, 2f);
            Image img = line.GetComponent<Image>();
            img.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.65f);
            img.raycastTarget = false;
        }

        public static TMP_Text CreateLabel(Transform parent, string text, float fontSize, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft,
            FontStyles style = FontStyles.Normal, float height = 30f)
        {
            GameObject go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            Material mat = GetCrispTmpMaterial(t.font);
            if (mat != null) t.fontSharedMaterial = mat;
            return t;
        }

        public static Button CreateButton(Transform parent, string label, Color bgCol, Action onClick,
            float height, float fontSize, out TMP_Text labelText, out Image bgImage,
            Color? hoverGlowCol = null)
        {
            GameObject go = new GameObject($"Btn_{label}", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            bgImage = go.AddComponent<Image>();
            bgImage.sprite = GetButtonFrameSprite(CyanBorder, 6);
            bgImage.type = Image.Type.Sliced;
            bgImage.color = bgCol;

            // Borda de brilho no hover
            GameObject glowGo = new GameObject("HoverGlow", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(go.transform, false);
            Stretch(glowGo, 0f, 0f);
            Image glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = GetBorderOverlaySprite(6, 3);
            glowImg.type = Image.Type.Sliced;
            glowImg.raycastTarget = false;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bgImage;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());

            ArcaneButtonFeedback feedback = go.AddComponent<ArcaneButtonFeedback>();
            feedback.Configure(glowImg, hoverGlowCol ?? GoldAccent, 1.04f);

            GameObject lblGo = new GameObject("Text", typeof(RectTransform));
            lblGo.transform.SetParent(go.transform, false);
            Stretch(lblGo, 10f, 3f);

            TextMeshProUGUI tmp = lblGo.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.text = label;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            Material mat = GetCrispTmpMaterial(tmp.font);
            if (mat != null) tmp.fontSharedMaterial = mat;
            labelText = tmp;

            return btn;
        }

        public static Button CreateSwatchButton(Transform parent, Color swatchColor, Action onClick, float height, out Image selectionBorder)
        {
            GameObject go = new GameObject("Swatch", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            Image fill = go.AddComponent<Image>();
            fill.sprite = GetButtonFrameSprite(new Color(0.1f, 0.14f, 0.22f, 1f), 4);
            fill.type = Image.Type.Sliced;
            fill.color = swatchColor;

            GameObject selGo = new GameObject("SelectedBorder", typeof(RectTransform), typeof(Image));
            selGo.transform.SetParent(go.transform, false);
            Stretch(selGo, 0f, 0f);
            selectionBorder = selGo.GetComponent<Image>();
            selectionBorder.sprite = GetBorderOverlaySprite(4, 3);
            selectionBorder.type = Image.Type.Sliced;
            selectionBorder.color = Color.clear;
            selectionBorder.raycastTarget = false;

            GameObject glowGo = new GameObject("HoverGlow", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(go.transform, false);
            Stretch(glowGo, 0f, 0f);
            Image glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = GetBorderOverlaySprite(4, 2);
            glowImg.type = Image.Type.Sliced;
            glowImg.raycastTarget = false;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = fill;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());

            ArcaneButtonFeedback feedback = go.AddComponent<ArcaneButtonFeedback>();
            feedback.Configure(glowImg, Color.white, 1.08f);
            return btn;
        }

        public static TMP_InputField CreateInputField(Transform parent, string placeholder, float height = 44f, float fontSize = 19f, bool isPassword = false)
        {
            GameObject go = new GameObject("InputField", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            Image bg = go.AddComponent<Image>();
            bg.sprite = GetPanelFrameSprite(PanelBgDeep, CyanBorder, false);
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;

            GameObject textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            Stretch(textArea, 14f, 6f);

            GameObject phGo = new GameObject("Placeholder", typeof(RectTransform));
            phGo.transform.SetParent(textArea.transform, false);
            Stretch(phGo, 0f, 0f);
            TextMeshProUGUI ph = phGo.AddComponent<TextMeshProUGUI>();
            ph.fontSize = fontSize;
            ph.fontStyle = FontStyles.Italic;
            ph.color = new Color(0.55f, 0.66f, 0.80f, 0.72f);
            ph.alignment = TextAlignmentOptions.MidlineLeft;
            ph.text = placeholder;

            GameObject txtGo = new GameObject("Text", typeof(RectTransform));
            txtGo.transform.SetParent(textArea.transform, false);
            Stretch(txtGo, 0f, 0f);
            TextMeshProUGUI txt = txtGo.AddComponent<TextMeshProUGUI>();
            txt.fontSize = fontSize;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.MidlineLeft;
            txt.richText = false;

            TMP_InputField input = go.AddComponent<TMP_InputField>();
            input.targetGraphic = bg;
            input.textViewport = textArea.GetComponent<RectTransform>();
            input.textComponent = txt;
            input.placeholder = ph;
            input.caretColor = GoldAccent;
            input.selectionColor = new Color(0.22f, 0.75f, 1f, 0.35f);
            if (isPassword) input.contentType = TMP_InputField.ContentType.Password;
            return input;
        }

        public static Slider CreateSlider(Transform parent, float min, float max, float value, Action<float> onChanged)
        {
            GameObject go = new GameObject("Slider", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 32f);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 32f;

            GameObject bg = new GameObject("Background", typeof(RectTransform));
            bg.transform.SetParent(go.transform, false);
            RectTransform bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.32f); bgRt.anchorMax = new Vector2(1f, 0.68f);
            bgRt.offsetMin = Vector2.zero; bgRt.offsetMax = Vector2.zero;
            Image bgImg = bg.AddComponent<Image>();
            bgImg.sprite = GetButtonFrameSprite(CyanBorder, 4);
            bgImg.type = Image.Type.Sliced;
            bgImg.color = new Color(0.10f, 0.14f, 0.24f, 1f);

            GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            RectTransform faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.32f); faRt.anchorMax = new Vector2(1f, 0.68f);
            faRt.offsetMin = Vector2.zero; faRt.offsetMax = Vector2.zero;

            GameObject fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(fillArea.transform, false);
            Stretch(fill, 0f, 0f);
            fill.AddComponent<Image>().color = CyanBorder;

            GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            Stretch(handleArea, 10f, 0f);

            GameObject handle = new GameObject("Handle", typeof(RectTransform));
            handle.transform.SetParent(handleArea.transform, false);
            RectTransform hRt = handle.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(22f, 28f);
            Image hImg = handle.AddComponent<Image>();
            hImg.sprite = GetButtonFrameSprite(Color.white, 4);
            hImg.type = Image.Type.Sliced;
            hImg.color = GoldAccent;

            Slider slider = go.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = hRt;
            slider.targetGraphic = hImg;
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return slider;
        }

        public static GameObject CreateRow(Transform parent, float height, float spacing = 10f)
        {
            GameObject row = new GameObject("Row", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row;
        }

        public static VerticalLayoutGroup AddVBox(GameObject go, float spacing = 10f, int padding = 20)
        {
            VerticalLayoutGroup vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = new RectOffset(padding, padding, padding, padding);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return vlg;
        }

        public static void Stretch(GameObject go, float padX, float padY)
        {
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
