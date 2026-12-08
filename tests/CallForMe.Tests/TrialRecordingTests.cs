using CallForMe.Api.Services.GeminiLive;
using Xunit;

namespace CallForMe.Tests;

public sealed class TrialRecordingTests
{
    private static short[] Tone(int count, short value) => Enumerable.Repeat(value, count).ToArray();

    private static short SampleAt(byte[] wav, int index) => BitConverter.ToInt16(wav, 44 + index * 2);

    [Fact]
    public void AssistantAudioIsPlacedAfterNowAndAfterWhatIsQueued()
    {
        var recording = new TrialRecording();
        recording.AddRemote(Tone(8000, 0));
        recording.AddAgent(Tone(4000, 100));
        recording.AddAgent(Tone(4000, 200));

        var wav = recording.ToWav()!;

        Assert.Equal(44 + 16000 * 2, wav.Length);
        Assert.Equal(0, SampleAt(wav, 7999));
        Assert.Equal(100, SampleAt(wav, 8000));
        Assert.Equal(200, SampleAt(wav, 12000));
    }

    [Fact]
    public void TalkingOverTheAssistantDropsWhatWasStillQueued()
    {
        var recording = new TrialRecording();
        recording.AddRemote(Tone(8000, 0));
        recording.AddAgent(Tone(8000, 100));
        recording.AddRemote(Tone(2000, 50));
        recording.DropQueuedAgent();

        var wav = recording.ToWav()!;

        Assert.Equal(44 + 10000 * 2, wav.Length);
        Assert.Equal(150, SampleAt(wav, 9000));
    }

    [Fact]
    public void LessThanASecondIsNotARecording()
    {
        var recording = new TrialRecording();
        recording.AddRemote(Tone(4000, 10));

        Assert.Null(recording.ToWav());
    }
}
