using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VampireSurvivors;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Contador da execução no próprio HUD do jogo: copia o ícone e o texto do contador de abates
    /// (mesma fonte, tamanho e contorno) e coloca logo abaixo do ouro, com o ícone do Dente.
    /// </summary>
    internal static class Hud
    {
        static MainGamePage _page;
        static GameObject _icon, _label;
        static TextMeshProUGUI _text;
        static Image _img;
        static float _nextFind;
        static string _last;
        static bool _failed;

        public static void Update(string text, bool evolved)
        {
            if (_failed) return;
            try
            {
                if (text == null) { Show(false); return; }
                if (!Build()) return;
                Show(true);
                if (text != _last) { _text.text = text; _last = text; }
                var sp = evolved && Injector.EyeSprite != null ? Injector.EyeSprite : Injector.FangSprite;
                if (_img != null && sp != null && _img.sprite != sp) _img.sprite = sp;
            }
            catch (Exception e) { _failed = true; Mechanics.Log?.LogWarning("Contador na tela desligado: " + e.Message); }
        }

        public static void Hide() { try { Show(false); } catch { } }

        static void Show(bool on)
        {
            if (_label != null && !_label.WasCollected && _label.activeSelf != on) _label.SetActive(on);
            if (_icon != null && !_icon.WasCollected && _icon.activeSelf != on) _icon.SetActive(on);
        }

        static bool Build()
        {
            if (_label != null && !_label.WasCollected && _page != null && !_page.WasCollected) return true;
            if (Time.unscaledTime < _nextFind) return false;
            _nextFind = Time.unscaledTime + 1f;
            _page = Object.FindObjectOfType<MainGamePage>();
            if (_page == null) return false;
            var kills = _page.KillsText;
            var coins = _page._CoinsText;
            var kIcon = _page.KillsIcon;
            if (kills == null) return false;

            // deslocamento: um "degrau" abaixo do ouro (mesmo espaçamento entre abates e ouro)
            float kY = kills.transform.position.y;
            if (coins != null && Mathf.Abs(coins.transform.position.y - kY) > 0.01f)
                _off = new Vector3(0, 2f * (coins.transform.position.y - kY), 0);
            else
            {
                var rt = kills.rectTransform;
                _off = new Vector3(0, -rt.rect.height * rt.lossyScale.y * 1.1f, 0);
            }

            _label = Clone(kills.gameObject, "StarDragonExecText");
            _text = _label.GetComponent<TextMeshProUGUI>();
            _text.color = new Color(0.62f, 0.80f, 1f);
            _text.raycastTarget = false;
            _label.transform.position = kills.transform.position + _off;

            if (kIcon != null && Injector.FangSprite != null)
            {
                _icon = Clone(kIcon.gameObject, "StarDragonExecIcon");
                _img = _icon.GetComponent<Image>();
                if (_img != null) { _img.preserveAspect = true; _img.color = Color.white; _img.raycastTarget = false; _img.sprite = Injector.FangSprite; }
                _icon.transform.position = kIcon.transform.position + _off;
            }
            _last = null;
            Mechanics.Log?.LogDebug("Contador da execução colocado no HUD (abaixo do ouro).");
            return true;
        }
        static Vector3 _off;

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
