using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using I2.Loc;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Newtonsoft.Json.Linq;
using UnityEngine;
using VampireSurvivors.Data;
using VampireSurvivors.Data.Weapons;
using VampireSurvivors.Framework;
using VampireSurvivors.Graphics;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Coloca o Dente e o Olho do Dragão Estelar nos dados do jogo, como se fossem de uma DLC:
    /// JSON das armas (clonado do Alho / Devorador de Almas e reescrito), dados convertidos, fábrica de armas
    /// (usa o comportamento do Alho para a aura), nomes traduzidos e os ícones.
    /// </summary>
    internal static class Injector
    {
        public static BepInEx.Logging.ManualLogSource Log;
        public static bool Injected;
        public const string Texture = "vsbp_stardragon";
        public const string FangFrame = "dente_dragao_estelar.png";
        public const string EyeFrame = "olho_dragao_estelar.png";
        public const string BreathFrame = "sopro_estelar.png";
        public static Sprite FangSprite, EyeSprite, BreathSprite;
        static readonly List<Object> Keep = new List<Object>();

        static WeaponType Fang => StarDragonPlugin.Fang;
        static WeaponType Breath => StarDragonPlugin.Breath;
        static WeaponType Eye => StarDragonPlugin.Eye;

        // ------------------------------------------------------------ dados
        /// <summary>Harmony: roda toda vez que o jogo (re)monta os dados convertidos (inicio e troca de DLCs).</summary>
        /// <summary>Os dados do jogo (guardados para a tela de seleção, onde ainda não existe partida).</summary>
        public static DataManager Data;

        public static void AfterBuildConvertedData(DataManager __instance)
        {
            Data = __instance;
            try { Inject(__instance); }
            catch (Exception e) { Log?.LogError("Falha ao injetar o Dente de Dragão Estelar: " + e); }
        }

        public static void Inject(DataManager dm)
        {
            var p = StarDragonPlugin.Instance;
            if (dm == null || p == null || !p.Enabled.Value) return;
            var raw = dm._AllWeaponData_k__BackingField;
            if (raw == null || !raw.ContainsKey(WeaponType.GARLIC)) { Log?.LogWarning("Dados do jogo ainda não carregados (sem Alho)."); return; }

            string garlic = raw[WeaponType.GARLIC].ToString();
            string soul = raw.ContainsKey(WeaponType.VORTEX) ? raw[WeaponType.VORTEX].ToString() : garlic; // Devorador de Almas
            ReadRefIcon(garlic);

            EnsureSprites();
            string fangJson = BuildFang(garlic, p);
            string eyeJson = BuildEye(soul, p);
            var jaFang = JArray.Parse(fangJson);
            var jaEye = JArray.Parse(eyeJson);
            // Sopro Estelar: a bola de fogo escondida do Astrelion Nox (clone da Varinha de Fogo)
            JArray jaBreath = null;
            if (raw.ContainsKey(WeaponType.FIREBALL))
            {
                try { jaBreath = JArray.Parse(BuildBreath(raw[WeaponType.FIREBALL].ToString(), p)); raw[Breath] = jaBreath; }
                catch (Exception e) { Log?.LogWarning("Sopro Estelar: " + e.Message); }
            }

            raw[Fang] = jaFang;
            raw[Eye] = jaEye;
            try
            {
                var merged = dm._allWeaponDataJson;
                if (merged != null) { merged[((int)Fang).ToString()] = JArray.Parse(fangJson); merged[((int)Eye).ToString()] = JArray.Parse(eyeJson); }
            }
            catch (Exception e) { Log?.LogWarning("JSON mesclado: " + e.Message); }

            var only = new Il2CppSystem.Collections.Generic.Dictionary<WeaponType, JArray>();
            only.Add(Fang, jaFang);
            only.Add(Eye, jaEye);
            if (jaBreath != null) only.Add(Breath, jaBreath);
            var conv = DataManager.ConvertWeaponDataJsonToObjects(only);
            var data = dm._weaponData;
            if (conv != null && data != null)
            {
                if (conv.ContainsKey(Fang)) data[Fang] = conv[Fang];
                if (conv.ContainsKey(Breath))
                {
                    var bl = conv[Breath];
                    if (bl != null && bl.Count > 1) bl.RemoveRange(1, bl.Count - 1); // só 1 nível: 1 bola de fogo
                    data[Breath] = bl;
                    Log?.LogDebug("Sopro Estelar (bola de fogo do Astrelion Nox) adicionado.");
                }
                if (conv.ContainsKey(Eye))
                {
                    // o Olho não tem níveis: fica só a primeira entrada (o resto vinha do Devorador de Almas)
                    var eyeLevels = conv[Eye];
                    if (eyeLevels != null && eyeLevels.Count > 1) eyeLevels.RemoveRange(1, eyeLevels.Count - 1);
                    data[Eye] = eyeLevels;
                    Log?.LogDebug($"Níveis: Dente {(conv.ContainsKey(Fang) ? conv[Fang].Count : 0)}, Olho {eyeLevels?.Count ?? 0}.");
                }
            }
            else Log?.LogWarning("Dados convertidos indisponíveis (conv=" + (conv != null) + ", data=" + (data != null) + ").");

            InjectFactories();
            AddToArcanas(dm);
            try { if (conv != null && conv.ContainsKey(Fang)) AddTerms(conv[Fang][0]); }
            catch (Exception e) { Log?.LogWarning("Nomes traduzidos: " + e.Message); }

            Injected = true;
            Log?.LogDebug("Dente/Olho do Dragão Estelar adicionados aos dados do jogo.");
        }

        static JsonObject First(string arr, out JsonArray a)
        {
            a = JsonNode.Parse(arr) as JsonArray ?? new JsonArray();
            if (a.Count == 0 || a[0] is not JsonObject o) { o = new JsonObject(); a = new JsonArray(o); }
            return o;
        }

        static string BuildFang(string garlicJson, StarDragonPlugin p)
        {
            var o = First(garlicJson, out var arr);
            o["name"] = "Star Dragon Fang";
            o["description"] = "Pulls nearby enemies in and executes those below a % of their health. The % grows with every enemy killed inside the area.";
            o["tips"] = "Best with: Area. Evolves with Attractorb at level 8.";
            o["power"] = 0; o["knockback"] = 0;
            o["area"] = p.AreaBase.Value;
            if (_fangPx != null) { o["texture"] = Texture; o["frameName"] = FangFrame; o["collectionFrame"] = FangFrame; }
            o["evoInto"] = ((int)Eye).ToString();
            o["evoSynergy"] = new JsonArray("MAGNET");
            o["isUnlocked"] = true; o["hidden"] = false; o["alwaysHidden"] = false; o["isSpecialOnly"] = false;
            o["isEvolution"] = false; o["isPowerUp"] = false; o["sealable"] = false;
            o["rarity"] = p.Rarity.Value;
            foreach (var k in new[] { "evolvesFrom", "requires", "requiresMax", "addEvolvedWeapon", "evolutionLine" }) o.Remove(k);

            var res = new JsonArray(JsonNode.Parse(o.ToJsonString()));
            for (int i = 1; i < 8; i++) res.Add(new JsonObject { ["area"] = p.AreaPerLevel.Value, ["power"] = 0 });
            return res.ToJsonString();
        }

        /// <summary>Sopro Estelar: Varinha de Fogo com 1 só bola, escondida (nunca aparece no level-up nem nos baús).</summary>
        static string BuildBreath(string fireJson, StarDragonPlugin p)
        {
            var o = First(fireJson, out var arr);
            o["name"] = "Star Breath";
            o["description"] = "Astrelion Nox's hidden fireball. Grows stronger with the execution.";
            o["tips"] = "";
            o["amount"] = 1;
            o["power"] = p.BreathPower.Value;
            o["isUnlocked"] = true; o["hidden"] = true; o["alwaysHidden"] = true; o["isSpecialOnly"] = true;
            o["isEvolution"] = false; o["isPowerUp"] = false; o["sealable"] = false;
            o["rarity"] = 0;
            // ícone próprio (relatório do fim da partida e coleção), no lugar do da Varinha de Fogo
            if (_breathPx != null) { o["texture"] = Texture; o["frameName"] = BreathFrame; o["collectionFrame"] = BreathFrame; }
            foreach (var k in new[] { "evoInto", "evoSynergy", "evolvesFrom", "requires", "requiresMax", "addEvolvedWeapon", "evolutionLine" }) o.Remove(k);
            return new JsonArray(JsonNode.Parse(o.ToJsonString())).ToJsonString();
        }

        static string BuildEye(string soulJson, StarDragonPlugin p)
        {
            var o = First(soulJson, out var arr);
            o["name"] = "Star Dragon Eye";
            o["description"] = "Evolved Star Dragon Fang. Two Fangs orbit the character with strong gravity fields; kills count double for the execution.";
            o["tips"] = "";
            o["power"] = 0; o["knockback"] = 0;
            o["area"] = p.EvoArea.Value;
            if (_eyePx != null || _fangPx != null) { o["texture"] = Texture; o["frameName"] = EyeFrame; o["collectionFrame"] = EyeFrame; }
            o["isUnlocked"] = true; o["hidden"] = false; o["alwaysHidden"] = false; o["isSpecialOnly"] = false;
            o["isEvolution"] = true; o["isPowerUp"] = false; o["sealable"] = false;
            o["rarity"] = 0;
            o["evolvesFrom"] = new JsonArray(((int)Fang).ToString());
            o["requires"] = new JsonArray("MAGNET");
            foreach (var k in new[] { "evoInto", "evoSynergy", "requiresMax", "addEvolvedWeapon" }) o.Remove(k);
            return new JsonArray(JsonNode.Parse(o.ToJsonString())).ToJsonString();
        }

        /// <summary>Põe o Dente e o Olho na lista de armas das cartas IX, XXI, VI e VIII (é a lista que a carta mostra).</summary>
        static void AddToArcanas(DataManager dm)
        {
            try
            {
                var all = dm.AllArcanas;
                if (all == null) { Log?.LogWarning("Arcanas: dados não encontrados."); return; }
                int n = 0;
                foreach (var t in new[] { ArcanaType.T09_DIVINE, ArcanaType.T21_BLOODY, ArcanaType.T06_SARABANDE, ArcanaType.T08_MAD_FOREST })
                {
                    if (!all.ContainsKey(t)) continue;
                    var a = all[t];
                    var list = a?.weapons;
                    if (list == null) { list = new Il2CppSystem.Collections.Generic.List<Il2CppSystem.Object>(); a.weapons = list; }
                    bool asText = list.Count > 0 && list[0] != null && list[0].GetIl2CppType().Name == "String";
                    foreach (var w in new[] { Fang, Eye })
                    {
                        if (Has(list, w)) continue;
                        list.Add(asText ? (Il2CppSystem.Object)(Il2CppSystem.String)((int)w).ToString() : BoxWeapon(w));
                        n++;
                    }
                }
                Log?.LogDebug($"Arcanas: Dente e Olho nas listas das cartas IX, XXI, VI e VIII ({n} entradas).");
            }
            catch (Exception e) { Log?.LogWarning("Arcanas: " + e.Message); }
        }

        static bool Has(Il2CppSystem.Collections.Generic.List<Il2CppSystem.Object> list, WeaponType w)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o == null) continue;
                try { if (o.ToString() == ((int)w).ToString() || o.ToString() == w.ToString()) return true; } catch { }
            }
            return false;
        }

        static unsafe Il2CppSystem.Object BoxWeapon(WeaponType w)
        {
            int v = (int)w;
            var p = IL2CPP.il2cpp_value_box(Il2CppClassPointerStore<WeaponType>.NativeClassPtr, (IntPtr)(&v));
            return new Il2CppSystem.Object(p);
        }

        /// <summary>Faz a fábrica de armas criar a aura do Alho / Devorador de Almas para os ids novos.</summary>
        public static void InjectFactories()
        {
            int n = 0;
            foreach (var f in Resources.FindObjectsOfTypeAll<WeaponFactory>())
            {
                var w = f?._weapons;
                if (w == null) continue;
                if (w.ContainsKey(WeaponType.GARLIC) && !w.ContainsKey(Fang)) { w[Fang] = w[WeaponType.GARLIC]; n++; }
                // o Olho também usa o comportamento do Alho (o Devorador cura; aqui só o desenho dele é usado)
                if (w.ContainsKey(WeaponType.GARLIC) && !w.ContainsKey(Eye)) { w[Eye] = w[WeaponType.GARLIC]; n++; }
                if (w.ContainsKey(WeaponType.FIREBALL) && !w.ContainsKey(Breath)) { w[Breath] = w[WeaponType.FIREBALL]; n++; }
            }
            if (n > 0) Log?.LogDebug($"Fábrica de armas: {n} entradas do Dragão Estelar.");
        }

        // ------------------------------------------------------------ nomes (I2 Localization)
        static void AddTerms(WeaponData wd)
        {
            var p = StarDragonPlugin.Instance;
            void Put(string term, string pt, string en)
            {
                if (string.IsNullOrEmpty(term)) return;
                foreach (var src in LocalizationManager.Sources)
                {
                    if (src == null) continue;
                    var td = src.GetTermData(term, false) ?? src.AddTerm(term);
                    if (td == null) continue;
                    for (int i = 0; i < src.mLanguages.Count; i++)
                    {
                        var code = (src.mLanguages[i].Code ?? "").ToLowerInvariant();
                        td.SetTranslation(i, code.StartsWith("pt") ? pt : en, null);
                    }
                    src.UpdateDictionary(true);
                }
            }
            Put(wd.GetLocalizedNameTerm(Fang), "Dente de Dragão Estelar", "Star Dragon Fang");
            // descrição curta, como as das outras armas; o resto aparece nas cartas de nível (Mechanics.LevelLine)
            Put(wd.GetLocalizedDescriptionTerm(Fang),
                "Puxa os inimigos e executa os que estão com pouca vida. Cada abate na área aumenta a execução.",
                "Pulls enemies in and executes those with low health. Every kill in the area raises the execution.");
            string magTerm = null;
            try { magTerm = wd.GetLocalizedNameTerm(WeaponType.MAGNET); } catch { }
            foreach (var src in LocalizationManager.Sources)
            {
                if (src == null) continue;
                var td = src.GetTermData(wd.GetLocalizedTipsTerm(Fang), false) ?? src.AddTerm(wd.GetLocalizedTipsTerm(Fang));
                var mag = magTerm != null ? src.GetTermData(magTerm, false) : null;
                for (int i = 0; i < src.mLanguages.Count; i++)
                {
                    var code = (src.mLanguages[i].Code ?? "").ToLowerInvariant();
                    string m = null;
                    try { m = mag?.GetTranslation(i, null, false); } catch { }
                    if (string.IsNullOrEmpty(m)) m = code.StartsWith("pt") ? "Atrator" : "Attractorb";
                    td?.SetTranslation(i, code.StartsWith("pt") ? $"Evolui com {m} no nível 8." : $"Evolves with {m} at level 8.", null);
                }
                src.UpdateDictionary(true);
            }
            Put(wd.GetLocalizedNameTerm(Eye), "Olho do Dragão Estelar", "Star Dragon Eye");
            Put(wd.GetLocalizedNameTerm(Breath), "Sopro Estelar", "Star Breath");
            Put(wd.GetLocalizedDescriptionTerm(Breath), "Bola de fogo escondida do Astrelion Nox. Fica mais forte com a execução.",
                "Astrelion Nox's hidden fireball. Grows stronger with the execution.");
            Put(wd.GetLocalizedDescriptionTerm(Eye), "Dois Dentes orbitam o personagem. Cada abate vale o dobro para a execução.",
                "Two Fangs orbit the character. Every kill counts double for the execution.");
            Log?.LogDebug("Nomes do Dragão Estelar adicionados (" + wd.GetLocalizedNameTerm(Fang) + ").");
        }

        // ------------------------------------------------------------ icones
        static bool _spritesRegistered, _regFailed;

        static string _dir, _refTex = "tps_lossless_icons", _refFrame = "Garlic.png";
        static byte[] _fangPx, _eyePx, _breathPx;
        static int _fw, _fh, _ew, _eh, _bw, _bh;
        static bool _forceRegister;

        /// <summary>Lê os PNGs no carregamento do mod (as texturas são criadas depois, já com o tamanho certo).</summary>
        public static void LoadSprites(string dir)
        {
            _dir = dir;
            _fangPx = Decode("dente_dragao_estelar.png", out _fw, out _fh);
            _eyePx = Decode("olho_dragao_estelar.png", out _ew, out _eh);
            _breathPx = Decode(BreathFrame, out _bw, out _bh);
        }

        static byte[] Decode(string file, out int w, out int h)
        {
            w = h = 0;
            var path = Path.Combine(_dir ?? ".", file);
            try
            {
                if (!File.Exists(path)) { Log?.LogWarning("Ícone não encontrado: " + path); return null; }
                return Png.Decode(File.ReadAllBytes(path), out w, out h);
            }
            catch (Exception e) { Log?.LogWarning("Ícone " + file + ": " + e.Message); return null; }
        }

        static void ReadRefIcon(string garlicJson)
        {
            try
            {
                var o = First(garlicJson, out _);
                var t = (string)o["texture"]; var f = (string)o["frameName"];
                if (!string.IsNullOrEmpty(t)) _refTex = t;
                if (!string.IsNullOrEmpty(f)) _refFrame = f;
            }
            catch { }
        }

        static float _nextRefTry;

        static Sprite FindReference()
        {
            try
            {
                var all = SpriteManager.Sprites;
                if (all != null)
                {
                    foreach (var k in new[] { _refFrame, Path.GetFileNameWithoutExtension(_refFrame) })
                    {
                        var key = (SpriteManager.StringHashCaseI)k;
                        if (all.ContainsKey(key) && all[key] != null) return all[key];
                    }
                }
                var refs = SpriteManager.SpriteTextureReference;
                var tk = (SpriteManager.StringHashCaseI)_refTex;
                if (refs != null && refs.ContainsKey(tk))
                {
                    var inner = refs[tk];
                    var fk = (SpriteManager.StringHashCaseI)_refFrame;
                    if (inner != null && inner.ContainsKey(fk) && inner[fk] != null) return inner[fk];
                }
                if (SpriteManager.IsTextureReferenceLoaded(_refTex)) return SpriteManager.GetSprite(_refFrame, _refTex, false);
            }
            catch { }
            return null;
        }

        static bool _refDone;
        static float _ppu;

        /// <summary>
        /// Cria os ícones e registra no gerenciador de sprites do jogo. Começa com o tamanho padrão dos ícones (16 px)
        /// e, quando acha o ícone do Alho, refaz exatamente do mesmo tamanho dele.
        /// </summary>
        public static void EnsureSprites(bool inRun = false)
        {
            if (_fangPx == null) return;
            bool remake = false;
            float refSize = 16f, refPpu = 100f;
            Sprite reference = null;
            if (FangSprite == null) remake = true;
            if (!_refDone && Time.unscaledTime >= _nextRefTry)
            {
                _nextRefTry = Time.unscaledTime + 0.5f;
                reference = FindReference();
                if (reference != null)
                {
                    _refDone = true;
                    refSize = Mathf.Max(reference.rect.width, reference.rect.height);
                    refPpu = reference.pixelsPerUnit;
                    float want = refPpu * Mathf.Max(_fw, _fh) / Mathf.Max(1f, refSize);
                    if (Mathf.Abs(want - _ppu) > 0.01f * want) remake = true;
                }
            }
            if (remake)
            {
                _ppu = refPpu * Mathf.Max(_fw, _fh) / Mathf.Max(1f, refSize);
                FangSprite = Make(_fangPx, _fw, _fh, "dente_dragao_estelar", _ppu);
                if (_breathPx != null) BreathSprite = Make(_breathPx, _bw, _bh, "sopro_estelar", refPpu * Mathf.Max(_bw, _bh) / Mathf.Max(1f, refSize));
                if (_eyePx != null) EyeSprite = Make(_eyePx, _ew, _eh, "olho_dragao_estelar", 1.2f * refPpu * Mathf.Max(_ew, _eh) / Mathf.Max(1f, refSize)); // o desenho do Olho ocupa o quadro todo: um pouco menor
                _forceRegister = true;
                Log?.LogDebug($"Ícones do Dragão Estelar criados (ppu {_ppu:0.#}, referência {(reference != null ? reference.name + " " + refSize + "px ppu " + refPpu : "padrão 16px")}).");
            }
            if (FangSprite == null || _regFailed) return;
            try
            {
                var refs = SpriteManager.SpriteTextureReference;
                if (refs == null) return; // tabelas do jogo ainda nao existem: tenta de novo depois
                if (!_forceRegister && refs.ContainsKey((SpriteManager.StringHashCaseI)Texture)) return; // ja registrado
                _forceRegister = false;
                Register(FangFrame, FangSprite);
                Register(EyeFrame, EyeSprite ?? FangSprite);
                if (BreathSprite != null) Register(BreathFrame, BreathSprite);
                if (!_spritesRegistered) Log?.LogDebug("Ícones do Dragão Estelar registrados.");
                _spritesRegistered = true;
            }
            catch (Exception e) { Log?.LogWarning("Registrar ícones: " + e.Message); _regFailed = true; }
        }

        static Sprite Make(byte[] px, int w, int h, string name, float ppu)
        {
            try
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                // PNG vem de cima para baixo; a textura do Unity e de baixo para cima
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
                var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
                sp.name = name;
                sp.hideFlags = HideFlags.HideAndDontSave;
                Keep.Add(tex); Keep.Add(sp);
                return sp;
            }
            catch (Exception e) { Log?.LogWarning("Criar ícone " + name + ": " + e.Message); return null; }
        }

        static void Register(string frame, Sprite sp)
        {
            string bare = Path.GetFileNameWithoutExtension(frame);
            // textura -> (frame -> sprite)
            var refs = SpriteManager.SpriteTextureReference;
            if (refs != null)
            {
                SpriteManager.StringHashCaseI tk = Texture;
                if (!refs.ContainsKey(tk)) refs[tk] = new Il2CppSystem.Collections.Generic.Dictionary<SpriteManager.StringHashCaseI, Sprite>();
                var inner = refs[tk];
                inner[(SpriteManager.StringHashCaseI)frame] = sp;
                inner[(SpriteManager.StringHashCaseI)bare] = sp;
            }
            var cache = SpriteManager.SpriteTextureCache;
            if (cache != null)
            {
                if (!cache.ContainsKey(Texture)) cache[Texture] = new Il2CppSystem.Collections.Generic.Dictionary<string, Sprite>();
                cache[Texture][frame] = sp;
                cache[Texture][bare] = sp;
            }
            var all = SpriteManager.Sprites;
            if (all != null) { all[(SpriteManager.StringHashCaseI)frame] = sp; all[(SpriteManager.StringHashCaseI)bare] = sp; }
        }

        // ------------------------------------------------------------ save
        /// <summary>Tira os ids novos da colecao salva, para o save nao depender do mod.</summary>
        public static void CleanSave(VampireSurvivors.Objects.PlayerOptions po)
        {
            try
            {
                var cfg = po?.Config;
                if (cfg == null) return;
                var col = cfg._CollectedWeapons_k__BackingField;
                if (col != null) { while (col.Contains(Fang)) col.Remove(Fang); while (col.Contains(Eye)) col.Remove(Eye); while (col.Contains(Breath)) col.Remove(Breath); }
                var unl = cfg._UnlockedWeapons_k__BackingField;
                if (unl != null) { while (unl.Contains(Fang)) unl.Remove(Fang); while (unl.Contains(Eye)) unl.Remove(Eye); while (unl.Contains(Breath)) unl.Remove(Breath); }
            }
            catch { }
        }
    }
}
