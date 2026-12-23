using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VampireSurvivors;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Painel do Dragão Estelar no próprio HUD do jogo: copia o ícone e o texto do contador de abates (mesma
    /// fonte, tamanho e contorno). Logo abaixo do ouro: a execução (ícone do Dente), o ninho do Astrelion Nox
    /// (ovo ou filhote, alternando as informações), a armadura dada pela execução e as rerrolagens do Astrelion.
    /// </summary>
    internal static class Hud
    {
        sealed class Line
        {
            public string Name;
            public int Step;              // degraus abaixo do contador de abates (2 = logo abaixo do ouro)
            public Color Color;
            public GameObject Icon, Label;
            public TextMeshProUGUI Text;
            public Image Img;
            public string Last;
        }

        static readonly Line _exec = new Line { Name = "StarDragonExec", Step = 2, Color = new Color(0.62f, 0.80f, 1f) };
        static readonly Line _nest = new Line { Name = "StarDragonNest", Step = 3, Color = new Color(0.62f, 0.80f, 1f) };
        static readonly Line _armor = new Line { Name = "StarDragonArmor", Step = 4, Color = new Color(0.78f, 0.84f, 0.95f) };
        static readonly Line _rerolls = new Line { Name = "StarDragonRerolls", Step = 5, Color = new Color(0.78f, 0.84f, 0.95f) };
        static Vector3 _labelBase, _iconBase;
        static MainGamePage _page;
        static float _nextFind;
        static bool _failed;
        static Vector3 _stepOff;

        /// <summary>Execução: texto (null esconde) e se mostra o ícone do Olho.</summary>
        public static void Update(string text, bool evolved)
        {
            var sp = evolved && Injector.EyeSprite != null ? Injector.EyeSprite : Injector.FangSprite;
            Set(_exec, text, sp);
        }

        /// <summary>Ninho do Astrelion Nox: texto (null esconde) e se os filhotes estão dormindo (ícone do filhote).</summary>
        public static void UpdateNest(string text, bool sleeping)
        {
            var sp = sleeping && Nest.PupSprite != null ? Nest.PupSprite : Nest.EggSprite;
            Set(_nest, text, sp);
        }

        /// <summary>Armadura e rerrolagens (null esconde). Sobem um degrau quando o ninho não aparece.</summary>
        public static void UpdateExtras(string armor, string rerolls)
        {
            int step = _nest.Last != null && _nest.Label != null && !_nest.Label.WasCollected && _nest.Label.activeSelf ? 4 : 3;
            if (armor != null) { Place(_armor, step); step++; }
            Place(_rerolls, step);
            Set(_armor, armor, null);
            Set(_rerolls, rerolls, null);
        }

        static void Place(Line l, int step)
        {
            if (l.Step == step) return;
            l.Step = step;
            if (l.Label != null && !l.Label.WasCollected) l.Label.transform.position = _labelBase + _stepOff * step;
            if (l.Icon != null && !l.Icon.WasCollected) l.Icon.transform.position = _iconBase + _stepOff * step;
        }

        public static void Hide()
        {
            try { Show(_exec, false); Show(_nest, false); Show(_armor, false); Show(_rerolls, false); } catch { }
        }

        static void Set(Line l, string text, Sprite sp)
        {
            if (_failed) return;
            try
            {
                if (text == null) { Show(l, false); return; }
                if (!Build(l, sp)) return;
                Show(l, true);
                if (text != l.Last) { l.Text.text = text; l.Last = text; }
                if (l.Img != null && sp != null && l.Img.sprite != sp) l.Img.sprite = sp;
            }
            catch (Exception e) { _failed = true; Mechanics.Log?.LogWarning("Indicadores na tela desligados: " + e.Message); }
        }

        static void Show(Line l, bool on)
        {
            if (l.Label != null && !l.Label.WasCollected && l.Label.activeSelf != on) l.Label.SetActive(on);
            if (l.Icon != null && !l.Icon.WasCollected && l.Icon.activeSelf != on) l.Icon.SetActive(on);
        }

        static bool Build(Line l, Sprite sp)
        {
            if (l.Label != null && !l.Label.WasCollected && _page != null && !_page.WasCollected) return true;
            if (_page == null || _page.WasCollected)
            {
                if (Time.unscaledTime < _nextFind) return false;
                _nextFind = Time.unscaledTime + 1f;
                _page = Object.FindObjectOfType<MainGamePage>();
                if (_page == null) return false;
            }
            var kills = _page.KillsText;
            var coins = _page._CoinsText;
            var kIcon = _page.KillsIcon;
            if (kills == null) return false;

            // um "degrau" = o espaçamento entre abates e ouro
            float kY = kills.transform.position.y;
            if (coins != null && Mathf.Abs(coins.transform.position.y - kY) > 0.01f)
                _stepOff = new Vector3(0, coins.transform.position.y - kY, 0);
            else
            {
                var rt = kills.rectTransform;
                _stepOff = new Vector3(0, -rt.rect.height * rt.lossyScale.y * 0.55f, 0);
            }
            var off = _stepOff * l.Step;
            _labelBase = kills.transform.position;
            if (kIcon != null) _iconBase = kIcon.transform.position;

            l.Label = Clone(kills.gameObject, l.Name + "Text");
            l.Text = l.Label.GetComponent<TextMeshProUGUI>();
            l.Text.color = l.Color;
            l.Text.raycastTarget = false;
            l.Label.transform.position = kills.transform.position + off;

            if (kIcon != null && sp != null)
            {
                l.Icon = Clone(kIcon.gameObject, l.Name + "Icon");
                l.Img = l.Icon.GetComponent<Image>();
                if (l.Img != null) { l.Img.preserveAspect = true; l.Img.color = Color.white; l.Img.raycastTarget = false; l.Img.sprite = sp; }
                l.Icon.transform.position = kIcon.transform.position + off;
            }
            l.Last = null;
            Mechanics.Log?.LogDebug($"Indicador {l.Name} colocado no HUD.");
            return true;
        }

        /// <summary>Copia só o visual (texto/imagem), sem tradução automática, animações, layout ou filhos.</summary>
        static GameObject Clone(GameObject src, string name)
        {
            var go = Object.Instantiate(src, src.transform.parent);
            go.name = name;
            var comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                var c = comps[i];
                if (c == null) continue;
                string n = c.GetIl2CppType().Name;
                if (n != "RectTransform" && n != "CanvasRenderer" && n != "TextMeshProUGUI" && n != "Image") Object.Destroy(c);
            }
            for (int i = go.transform.childCount - 1; i >= 0; i--) Object.Destroy(go.transform.GetChild(i).gameObject);
            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            return go;
        }
    }
}
