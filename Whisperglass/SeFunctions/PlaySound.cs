using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Config;
using Dalamud.Plugin.Services;
using NAudio.Wave;

namespace Whisperglass.SeFunctions;

internal sealed record Clip(short[] Samples, int Rate, float Gain)
{
    internal static Clip Read(Sounds sound)
    {
        int index = sound.ToIdx();
        if (index <= 0) throw new ArgumentOutOfRangeException(nameof(sound));
        if (index > 16)
        {
            using var stream = typeof(Clip).Assembly.GetManifestResourceStream($"Alert.{index}.pcm")
                ?? throw new InvalidDataException("Missing alert resource");
            var samples = new short[stream.Length / 2];
            stream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()));
            return new Clip(samples, 44100, 0.65f);
        }

        return Synthesize(index);
    }

    private static Clip Synthesize(int index)
    {
        const int rate = 44100;
        (double hz, double end, double duration, double partial, double mix, double echo) = index switch
        {
            1 => (1040, 1040, .60, 2.71, .35, 0),
            2 => (405, 402, .82, 2.32, .28, 0),
            3 => (1450, 710, .26, 1.98, .18, 0),
            4 => (1810, 1740, .14, 1.49, .43, 0),
            5 => (310, 195, .43, 3.15, .25, 0),
            6 => (620, 850, .32, 1.51, .24, .14),
            7 => (890, 2020, .17, 2.01, .1, 0),
            8 => (1280, 1280, .94, 2.47, .44, 0),
            9 => (246, 220, .18, 3.64, .52, 0),
            10 => (1620, 1615, .50, 1.33, .31, .09),
            11 => (460, 430, .16, 2.02, .22, .18),
            12 => (375, 1100, .23, 2.30, .13, 0),
            13 => (557, 556, .64, 1.50, .4, 0),
            14 => (740, 720, .46, 2.6, .21, .23),
            15 => (525, 285, .72, 2.24, .39, 0),
            16 => (840, 840, .39, 2.03, .12, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
        var samples = new short[(int)((duration + echo) * rate)];
        double Strike(double t)
        {
            if (t <= 0 || t >= duration) return 0;
            double u = t / duration;
            double phase = Math.Tau * t * (hz + (end - hz) * u / 2);
            double envelope = Math.Min(1, t * 250) * Math.Exp(-5 * u) * Math.Min(1, (duration - t) * 100);
            return envelope * (Math.Sin(phase) + mix * Math.Exp(-3 * u) * Math.Sin(phase * partial));
        }
        for (int i = 0; i < samples.Length; i++)
        {
            double t = i / (double)rate;
            samples[i] = (short)(14500 * (Strike(t) + (echo > 0 ? 0.52 * Strike(t - echo) : 0)));
        }
        return new Clip(samples, rate, 0.65f);
    }
}

internal sealed class EffectSamples(Clip clip, Func<float> gain) : ISampleProvider
{
    private int position;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(clip.Rate, 1);
    public int Read(Span<float> buffer)
    {
        float scale = gain() * clip.Gain / 32768f;
        int count = Math.Min(buffer.Length, clip.Samples.Length - position);
        for (int i = 0; i < count; i++) buffer[i] = clip.Samples[position++] * scale;
        return count;
    }
}

internal sealed class AlertAudio : IDisposable
{
    private readonly IGameConfig? settings;
    private readonly IFramework? framework;
    private readonly IPluginLog logger;
    private readonly Dictionary<Sounds,Clip> clips = new();
    private readonly AutoResetEvent wake = new(false);
    private volatile float gain;
    private volatile bool stopping;
    private volatile bool busy;
    private int requested, pending;
    private long nextPoll;
    private Task? worker;
    private volatile string error = "";

    internal AlertAudio(IGameConfig? settings, IFramework? framework, IPluginLog logger)
    {
        this.settings = settings;
        this.framework = framework;
        this.logger = logger;
        if (framework != null) framework.Update += Update;
    }

    internal static float Volume(uint master, uint effects, bool masterMute, bool effectsMute) =>
        masterMute || effectsMute || master > 100 || effects > 100 ? 0 : master * effects / 10000f;

    internal static float ReadVolume(IGameConfig? settings)
    {
        if (settings == null || !settings.TryGet(SystemConfigOption.SoundMaster, out uint master) ||
            !settings.TryGet(SystemConfigOption.SoundSe, out uint effects) ||
            !settings.TryGet(SystemConfigOption.IsSndMaster, out bool mute) ||
            !settings.TryGet(SystemConfigOption.IsSndSe, out bool muteEffects)) return 0;
        return Volume(master, effects, mute, muteEffects);
    }

    internal void Play(Sounds sound)
    {
        if (sound.ToIdx() > 0) Interlocked.Exchange(ref requested, (int)sound);
    }

    private void Update(IFramework _)
    {
        int id = Interlocked.Exchange(ref requested, 0);
        if (stopping || (id == 0 && (!busy || Environment.TickCount64 < nextPoll))) return;
        nextPoll = Environment.TickCount64 + 32;
        gain = ReadVolume(settings);
        if (id == 0 || gain <= 0) return;
        busy = true;
        Interlocked.Exchange(ref pending, id);
        worker ??= Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        wake.Set();
    }

    internal static WasapiPlayer OpenPlayer() =>
        new WasapiPlayerBuilder().WithSharedMode().WithEventSync().WithLatency(65).Build();

    private void Run()
    {
        while (!stopping)
        {
            wake.WaitOne();
            while (!stopping)
            {
                int id = Interlocked.Exchange(ref pending, 0);
                if (id == 0) break;
                busy = true;
                try
                {
                    var sound = (Sounds)id;
                    if (!clips.TryGetValue(sound, out var clip))
                        clips[sound] = clip = Clip.Read(sound);
                    if (gain <= 0 || stopping || Volatile.Read(ref pending) != 0) continue;
                    using var output = AlertAudio.OpenPlayer();
                    output.Init(new EffectSamples(clip, () => gain).ToWaveProvider16());
                    error = "";
                    output.PlaybackStopped += (_, e) =>
                    {
                        if (e.Exception != null) error = "Alert playback interrupted. Check your playback device.";
                    };
                    output.Play();
                    while (!stopping && gain > 0 && output.PlaybackState == PlaybackState.Playing)
                        if (wake.WaitOne(25) && Volatile.Read(ref pending) != 0) break;
                    output.Stop();
                }
                catch (Exception ex)
                {
                    if (error.Length == 0) logger.Warning(ex, "Whisperglass alert playback failed.");
                    error = "Alert playback failed. See the Dalamud log for details.";
                }
                finally { busy = false; }
            }
        }
    }

    internal bool Select(string label, ref int value, bool inherit, int fallback = 0)
    {
        bool changed = false;
        ImGui.PushID(label);
        ImGui.SetNextItemWidth(165);
        if (ImGui.BeginCombo("##sound", value < 0 ? "Default" : SoundsExtensions.FromIdx(value).ToName()))
        {
            for (int i = inherit ? -1 : 0; i <= SoundsExtensions.Last; i++)
            {
                if (i == 17) { ImGui.Separator(); ImGui.TextDisabled("Custom sounds"); }
                if (ImGui.Selectable(i < 0 ? "Default" : SoundsExtensions.FromIdx(i).ToName(), i == value))
                {
                    value = i;
                    changed = true;
                }
                if (i == value) ImGui.SetItemDefaultFocus();
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        var preview = SoundsExtensions.FromIdx(value < 0 ? fallback : value);
        ImGui.BeginDisabled(preview.ToIdx() <= 0);
        if (ImGui.SmallButton("Test")) Play(preview);
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.TextUnformatted(label);
        ImGui.PopID();
        return changed;
    }

    internal string Error => error;

    public void Dispose()
    {
        if (framework != null) framework.Update -= Update;
        stopping = true;
        wake.Set();
        worker?.GetAwaiter().GetResult();
        wake.Dispose();
    }
}
