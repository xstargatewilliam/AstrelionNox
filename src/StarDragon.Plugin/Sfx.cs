using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using VampireSurvivors.Framework;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Sons do mod (arquivos WAV do próprio mod): disparo e acerto do Sopro Estelar, execução do Dente e do Olho,
    /// e ovo, filhote e partida do ninho. Seguem o volume de efeitos do jogo, têm volume próprio no menu e um limite
    /// de repetição para não virar barulho. A execução tem prioridade: logo depois dela, disparo e acerto ficam mudos.
    /// Um som cujo arquivo não existe é só pulado.
    /// </summary>
    internal static class Sfx
    {
        public enum Kind { Shot, Hit, ExecFang, ExecEye, Egg, Hatch, Leave }

        static readonly Dictionary<Kind, AudioClip> _clips = new Dictionary<Kind, AudioClip>();
        static readonly Dictionary<Kind, float> _next = new Dictionary<Kind, float>();
        static readonly Dictionary<Kind, float> _gap = new Dictionary<Kind, float>
        {
            { Kind.Shot, 0.10f }, { Kind.Hit, 0.08f }, { Kind.ExecFang, 0.12f }, { Kind.ExecEye, 0.18f },
            { Kind.Egg, 0.5f }, { Kind.Hatch, 0.5f }, { Kind.Leave, 1f }
        };
        static readonly Dictionary<Kind, float> _gain = new Dictionary<Kind, float>
        {
            { Kind.Shot, 0.55f }, { Kind.Hit, 0.6f }, { Kind.ExecFang, 0.7f }, { Kind.ExecEye, 0.75f },
            { Kind.Egg, 0.6f }, { Kind.Hatch, 0.65f }, { Kind.Leave, 0.65f }
        };
        const float ExecPriority = 0.15f;   // depois de uma execução, disparo e acerto esperam este tempo
        static float _lastExec = -10f;
        static AudioSource _src;
        static float _gameSfx = 1f;
        static bool _failed;
        static string _dir;

        public static void Load(string dir) { _dir = dir; }

        public static void Hook(Harmony h)
        {
            try
            {
                var m = AccessTools.Method(typeof(SoundManager), "UpdateSfxVolume");
                if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(Sfx), nameof(BeforeSfxVolume)));
            }
            catch (Exception e) { Mechanics.Log?.LogDebug("Sons: volume do jogo indisponível: " + e.Message); }
        }

        static void BeforeSfxVolume(float __0) { _gameSfx = Mathf.Clamp01(__0); }

        /// <summary>Volume de efeitos do jogo, capturado quando o jogo o aplica (começa em 100%).</summary>
        static float GameVolume() => _gameSfx;

        public static void Play(Kind k)
        {
            if (_failed || !StarDragonPlugin.Instance.SoundOn.Value) return;
            float now = Time.unscaledTime;
            if ((k == Kind.Shot || k == Kind.Hit) && now - _lastExec < ExecPriority) return;
            if (_next.TryGetValue(k, out float t) && now < t) return;
            if (k == Kind.ExecFang || k == Kind.ExecEye) _lastExec = now;
            _next[k] = now + _gap[k];
            try
            {
                var clip = Clip(k);
                if (clip == null) return;
                if (_src == null || _src.WasCollected)
                {
                    var go = new GameObject("StarDragonSfx");
                    Object.DontDestroyOnLoad(go);
                    _src = go.AddComponent<AudioSource>();
                    _src.playOnAwake = false; _src.spatialBlend = 0f;
                }
                float vol = Mathf.Clamp01(StarDragonPlugin.Instance.SoundVolume.Value) * _gain[k] * GameVolume();
                if (vol > 0.001f) _src.PlayOneShot(clip, vol);
            }
            catch (Exception e) { _failed = true; Mechanics.Log?.LogWarning("Sons desligados: " + e.Message); }
        }

        static AudioClip Clip(Kind k)
        {
            if (_clips.TryGetValue(k, out var c)) return c;
            string file = k switch
            {
                Kind.Shot => "som_estrela_disparo.wav",
                Kind.Hit => "som_estrela_acerto.wav",
                Kind.ExecFang => "som_execucao_dente.wav",
                Kind.ExecEye => "som_execucao_olho.wav",
                Kind.Egg => "som_ovo.wav",
                Kind.Hatch => "som_filhote.wav",
                _ => "som_partida.wav",
            };
            c = null;
            try
            {
                var path = Path.Combine(_dir ?? ".", file);
                if (File.Exists(path)) c = FromWav(File.ReadAllBytes(path), Path.GetFileNameWithoutExtension(file));
                else Mechanics.Log?.LogDebug("Sons: arquivo não encontrado (som pulado): " + path);
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Sons: " + file + ": " + e.Message); }
            _clips[k] = c;
            return c;
        }

        /// <summary>WAV PCM de 16 bits (mono ou estéreo) para AudioClip.</summary>
        static AudioClip FromWav(byte[] b, string name)
        {
            if (b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F') throw new Exception("não é WAV");
            int pos = 12, channels = 1, rate = 44100, bits = 16, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
                int len = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { channels = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
                else if (id == "data") { dataPos = pos + 8; dataLen = Math.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            if (dataPos < 0 || bits != 16) throw new Exception("formato não suportado");
            int samples = dataLen / 2;
            var data = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(samples);
            for (int i = 0; i < samples; i++) data[i] = BitConverter.ToInt16(b, dataPos + i * 2) / 32768f;
            var clip = AudioClip.Create("stardragon_" + name, samples / channels, channels, rate, false);
            clip.SetData(data, 0);
            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return clip;
        }
    }
}
