using Godot;

// Small self-contained sound-effects helper shared by every game mode.
//
// All clips are synthesised procedurally at load time (simple sine tones with an
// exponential decay envelope), so the prototype needs no audio asset files and
// stays a single, portable project. A tiny pool of players lets rapid sounds -
// e.g. a robot taking many steps in a row - overlap instead of cutting off.
//
// Usage: add one instance as a child of a scene and call Move()/Turn()/Bump()/
// Fail()/Win()/Blip() at the matching moment.
public partial class Sfx : Node
{
	private const int SampleRate = 22050;

	private AudioStreamPlayer[] _voices;
	private int _next;

	private AudioStreamWav _move, _turn, _bump, _fail, _win, _blip;

	public override void _Ready()
	{
		_voices = new AudioStreamPlayer[4];
		for (int i = 0; i < _voices.Length; i++)
		{
			_voices[i] = new AudioStreamPlayer { Bus = "Master" };
			AddChild(_voices[i]);
		}

		// Robot stepping forward: short, soft high tick.
		_move = Wav(Note(523f, 0.06f, 0.22f, decay: 22f, harm: 0.1f));
		// Robot turning: a touch lower, so a turn is audibly different from a step.
		_turn = Wav(Note(392f, 0.06f, 0.20f, decay: 20f, harm: 0.1f));
		// Crashed into a wall: low, buzzy thud.
		_bump = Wav(Note(120f, 0.20f, 0.35f, decay: 9f, harm: 0.6f));
		// Ran but did not solve it: two descending notes (a gentle "nope").
		_fail = Wav(Concat(
			Note(330f, 0.12f, 0.26f, decay: 10f),
			Note(247f, 0.20f, 0.26f, decay: 9f)));
		// Level solved: bright ascending C-E-G arpeggio.
		_win = Wav(Concat(
			Note(523f, 0.10f, 0.28f, decay: 8f),
			Note(659f, 0.10f, 0.28f, decay: 8f),
			Note(784f, 0.24f, 0.30f, decay: 6f)));
		// Neutral confirming blip (a placed guess, a correctly locked cell).
		_blip = Wav(Note(659f, 0.07f, 0.20f, decay: 18f, harm: 0.1f));
	}

	public void Move() => Play(_move);
	public void Turn() => Play(_turn);
	public void Bump() => Play(_bump);
	public void Fail() => Play(_fail);
	public void Win() => Play(_win);
	public void Blip() => Play(_blip);

	private void Play(AudioStreamWav clip)
	{
		if (clip == null || _voices == null) return;
		var v = _voices[_next];
		_next = (_next + 1) % _voices.Length;
		v.Stream = clip;
		v.Play();
	}

	// ---- Tiny synth ----------------------------------------------------------

	// One note: sine fundamental (+ optional 2nd harmonic) under an exponential
	// decay envelope. A short fade-out avoids a click at the tail.
	private static float[] Note(float hz, float seconds, float volume, float decay, float harm = 0f)
	{
		int n = (int)(SampleRate * seconds);
		var s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = (float)i / SampleRate;
			float env = Mathf.Exp(-decay * t);
			// Linear fade over the last ~8 ms so the sample ends silently.
			float tail = Mathf.Min(1f, (n - i) / (SampleRate * 0.008f));
			float w = Mathf.Sin(Mathf.Tau * hz * t)
					  + harm * Mathf.Sin(Mathf.Tau * hz * 2f * t);
			s[i] = w * env * tail * volume;
		}
		return s;
	}

	private static float[] Concat(params float[][] parts)
	{
		int total = 0;
		foreach (var p in parts) total += p.Length;
		var s = new float[total];
		int o = 0;
		foreach (var p in parts)
		{
			System.Array.Copy(p, 0, s, o, p.Length);
			o += p.Length;
		}
		return s;
	}

	private static AudioStreamWav Wav(float[] samples)
	{
		var bytes = new byte[samples.Length * 2];
		for (int i = 0; i < samples.Length; i++)
		{
			short v = (short)(Mathf.Clamp(samples[i], -1f, 1f) * 32767f);
			bytes[i * 2] = (byte)(v & 0xff);
			bytes[i * 2 + 1] = (byte)((v >> 8) & 0xff);
		}
		return new AudioStreamWav
		{
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = SampleRate,
			Stereo = false,
			Data = bytes,
		};
	}
}
