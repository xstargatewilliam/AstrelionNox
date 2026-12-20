using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Arte própria da área e dos efeitos (PNGs na pasta do plugin). Os PNGs são lidos no carregamento do mod
    /// e os sprites são criados na primeira vez que alguém pede (já com o Unity pronto).
    /// Se um PNG faltar, a propriedade correspondente devolve null e quem usa volta ao desenho do Devorador de Almas.
    /// Estes sprites só existem no mundo: não são registrados no SpriteManager (só os ícones precisam disso).
    /// </summary>
    internal static class Art
    {
        sealed class Entry { public byte[] Px; public int W, H; public Sprite Sprite; public bool Tried; }

        static readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        static readonly List<Object> _keep = new List<Object>();

        public const string RingFile = "area_anel.png";        // anel principal da área (já azul)
        public const string BgFile = "area_fundo.png";         // galáxia em cinza, pintada no código
        public const string GoldFile = "olho_moldura.png";     // anel dourado externo do Olho
        public const string CometFile = "cometa.png";          // Dentes que orbitam o Olho (cabeça para cima)
        public const string StarFile = "estrela.png";          // estrela azul (execução do Dente)
        public const string StarGoldFile = "estrela_dourada.png"; // estrela dourada (execução do Olho)
        public const string StarWhiteFile = "estrela_branca.png"; // estrela neutra, para pintar (estrelas do Olho)
        public const string GlowFile = "brilho.png";           // brilho suave do impacto

        public static Sprite Ring => Get(RingFile);
        public static Sprite Bg => Get(BgFile);
        public static Sprite Gold => Get(GoldFile);
        public static Sprite Comet => Get(CometFile);
        public static Sprite Star => Get(StarFile);
        public static Sprite StarGold => Get(StarGoldFile);
        public static Sprite StarWhite => Get(StarWhiteFile);
        public static Sprite Glow => Get(GlowFile);

        public static void Load(string dir)
        {
            int ok = 0;
            foreach (var f in new[] { RingFile, BgFile, GoldFile, CometFile, StarFile, StarGoldFile, StarWhiteFile, GlowFile })
            {
                var e = new Entry();
                var path = Path.Combine(dir ?? ".", f);
                try
                {
                    if (File.Exists(path)) { e.Px = Png.Decode(File.ReadAllBytes(path), out e.W, out e.H); ok++; }
                    else Mechanics.Log?.LogWarning("Arte não encontrada (usando a do jogo): " + path);
                }
                catch (Exception ex) { Mechanics.Log?.LogWarning("Arte " + f + ": " + ex.Message); }
                _entries[f] = e;
            }
            Mechanics.Log?.LogDebug($"Arte do Dragão Estelar: {ok} de {_entries.Count} imagens lidas.");
        }

        static Sprite Get(string file)
        {
            if (!_entries.TryGetValue(file, out var e) || e.Px == null) return null;
            if (e.Sprite != null && !e.Sprite.WasCollected) return e.Sprite;
            if (e.Tried) return null;
            e.Tried = true;
            e.Sprite = Make(e.Px, e.W, e.H, "stardragon_" + Path.GetFileNameWithoutExtension(file));
            return e.Sprite;
        }

        static Sprite Make(byte[] px, int w, int h, string name)
        {
            try
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                // PNG vem de cima para baixo; a textura do Unity é de baixo para cima
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int o = ((h - 1 - y) * w + x) * 4;
                        tex.SetPixel(x, y, new Color(px[o] / 255f, px[o + 1] / 255f, px[o + 2] / 255f, px[o + 3] / 255f));
                    }
                tex.Apply(false, false);
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.name = name;
                tex.hideFlags = HideFlags.HideAndDontSave;
                // ppu fixo: quem usa sempre escala pelo raio/tamanho desejado no mundo
                var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sp.name = name;
                sp.hideFlags = HideFlags.HideAndDontSave;
                _keep.Add(tex); _keep.Add(sp);
                return sp;
            }
            catch (Exception ex) { Mechanics.Log?.LogWarning("Criar arte " + name + ": " + ex.Message); return null; }
        }
    }
}
