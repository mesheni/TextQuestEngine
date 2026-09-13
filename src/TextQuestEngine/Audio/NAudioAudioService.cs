using NAudio;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using TextQuestEngine.Core;

namespace TextQuestEngine.Audio;

/// <summary>
/// NAudio-реализация <see cref="IAudioService"/> (только Windows): один <see cref="WaveOutEvent"/>
/// выводит микс (<see cref="MixingSampleProvider"/>, 44.1 кГц/stereo/float). Музыка — зацикленный
/// трек с отдельной громкостью, звуки — разовые входы микса, освобождаются по окончании.
/// Отсутствующий/битый файл не роняет сессию: тихий пропуск (валидатор предупреждает автора).
/// Создание — только через <see cref="TryCreate"/>: сбой устройства даёт NullAudioService.
/// </summary>
public sealed class NAudioAudioService : IAudioService
{
    private readonly IWavePlayer _output;
    private readonly MixingSampleProvider _mixer;
    private readonly List<IDisposable> _musicChain = [];
    private ISampleProvider? _musicInput;
    private VolumeSampleProvider? _musicVolume;
    private float _soundVolume = 0.8f;

    private NAudioAudioService()
    {
        _output = new WaveOutEvent();
        _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(44100, 2))
        {
            ReadFully = true,
        };
        _output.Init(_mixer);
        _output.Play();
    }

    /// <summary>Создаёт сервис; при недоступном аудиовыходе — <see cref="NullAudioService"/>.</summary>
    public static IAudioService TryCreate()
    {
        try
        {
            return new NAudioAudioService();
        }
        catch (Exception ex) when (ex is
                DllNotFoundException or TypeInitializationException or InvalidOperationException
                or TimeoutException or IOException or MmException
                or System.Runtime.InteropServices.COMException)
        {
            return new NullAudioService();
        }
    }

    /// <inheritdoc/>
    public void PlayMusic(string filePath, bool loop = true)
    {
        try
        {
            StopMusic();
            var reader = new AudioFileReader(filePath);
            _musicChain.Add(reader);

            var source = BuildChannel(reader);
            if (loop)
            {
                source = new LoopingSampleProvider(reader, source);
            }

            _musicVolume = new VolumeSampleProvider(source);
            _musicInput = _musicVolume;
            _mixer.AddMixerInput(_musicInput);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            // Битый/неподдерживаемый файл — тихий пропуск, музыка просто не играет.
            CleanupMusic();
        }
    }

    /// <inheritdoc/>
    public void StopMusic()
    {
        if (_musicInput is not null)
        {
            try
            {
                _mixer.RemoveMixerInput(_musicInput);
            }
            catch (InvalidOperationException)
            {
                // Вход уже удалён (гонка с окончанием трека) — не критично.
            }
        }

        CleanupMusic();
    }

    /// <inheritdoc/>
    public void PlaySound(string filePath)
    {
        try
        {
            var reader = new AudioFileReader(filePath);
            var channel = BuildChannel(reader);
            var volume = new VolumeSampleProvider(channel) { Volume = _soundVolume };
            EventHandler<SampleProviderEventArgs>? onEnded = null;
            onEnded = (_, args) =>
            {
                if (!ReferenceEquals(args.SampleProvider, volume))
                {
                    return;
                }

                _mixer.MixerInputEnded -= onEnded;
                reader.Dispose();
            };

            _mixer.MixerInputEnded += onEnded;
            _mixer.AddMixerInput(volume);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            // Битый/неподдерживаемый файл — тихий пропуск.
        }
    }

    /// <inheritdoc/>
    public void SetMusicVolume(double volume)
    {
        var clamped = (float)Math.Clamp(volume, 0.0, 1.0);
        if (_musicVolume is not null)
        {
            _musicVolume.Volume = clamped;
        }
    }

    /// <inheritdoc/>
    public void SetSoundVolume(double volume) => _soundVolume = (float)Math.Clamp(volume, 0.0, 1.0);

    /// <inheritdoc/>
    public void StopAll()
    {
        StopMusic();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        StopMusic();
        _output.Dispose();
    }

    /// <summary>Приводит трек к формату микса: mono→stereo и ресемплирование в 44.1 кГц.</summary>
    private ISampleProvider BuildChannel(AudioFileReader reader)
    {
        ISampleProvider channel = reader;
        if (channel.WaveFormat.Channels == 1)
        {
            channel = new MonoToStereoSampleProvider(channel);
        }

        if (channel.WaveFormat.SampleRate != _mixer.WaveFormat.SampleRate)
        {
            channel = new WdlResamplingSampleProvider(channel, _mixer.WaveFormat.SampleRate);
        }

        return channel;
    }

    private void CleanupMusic()
    {
        _musicInput = null;
        _musicVolume = null;
        foreach (var disposable in _musicChain)
        {
            disposable.Dispose();
        }

        _musicChain.Clear();
    }

    /// <summary>
    /// Зацикливание: по концу источник перематывается через <see cref="AudioFileReader.Position"/>
    /// (обёртки конвертации над ним не имеют состояния — сброс reader'а перезапускает всю цепочку).
    /// </summary>
    private sealed class LoopingSampleProvider(AudioFileReader reader, ISampleProvider source) : ISampleProvider
    {
        public WaveFormat WaveFormat => source.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            var read = 0;
            while (read < count)
            {
                var portion = source.Read(buffer, offset + read, count - read);
                if (portion == 0)
                {
                    break; // источник не даёт данных (например, нулевой файл) — не зависаем
                }

                read += portion;
                if (read < count)
                {
                    reader.Position = 0;
                }
            }

            return read;
        }
    }
}
