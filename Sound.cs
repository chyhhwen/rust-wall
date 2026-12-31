using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

// 聲音。音效當場合成，音樂是 music/ 裡的九首鋼琴。
public partial class Sound : Node
{
	// Noise 是雜訊
	internal enum Wave { Sine, Triangle, Square, Sawtooth, Noise }

	// 波形、起始頻率、結束頻率、秒數、音量、晚幾秒
	internal readonly record struct Tone(Wave Wave, double From, double To, double Secs, double Volume, double Wait = 0);

	internal static readonly Dictionary<string, Tone[]> Sounds = new()
	{
		["jump"] = [new(Wave.Triangle, 260, 430, 0.12, 0.16)],
		["dash"] = [new(Wave.Noise, 2600, 500, 0.24, 0.2)],
		["swing"] = [new(Wave.Noise, 3200, 1400, 0.09, 0.1)],
		["hit"] = [new(Wave.Square, 210, 90, 0.09, 0.12), new(Wave.Noise, 2400, 700, 0.07, 0.16)],
		["clank"] = [new(Wave.Triangle, 1250, 1120, 0.2, 0.12), new(Wave.Triangle, 1870, 1700, 0.13, 0.07)],
		["break"] = [new(Wave.Noise, 900, 120, 0.35, 0.3), new(Wave.Square, 120, 45, 0.25, 0.1)],
		["hurt"] = [new(Wave.Sawtooth, 330, 110, 0.22, 0.14)],
		["dead"] = [new(Wave.Sawtooth, 240, 40, 0.8, 0.16)],
		["heal"] = [new(Wave.Sine, 620, 930, 0.14, 0.16)],
		["spit"] = [new(Wave.Sine, 180, 420, 0.13, 0.11)],
		["wind"] = [new(Wave.Sawtooth, 70, 165, 0.42, 0.1)],
		["gate"] = [new(Wave.Noise, 300, 70, 0.4, 0.34), new(Wave.Square, 75, 40, 0.3, 0.13)],
		// 兩下、停、一下
		["knock"] = [new(Wave.Triangle, 420, 300, 0.12, 0.3), new(Wave.Triangle, 420, 300, 0.12, 0.3, 0.2), new(Wave.Triangle, 420, 300, 0.16, 0.3, 0.72)],
		["echo"] = [new(Wave.Sine, 360, 280, 0.3, 0.1), new(Wave.Sine, 360, 280, 0.3, 0.1, 0.22), new(Wave.Sine, 360, 280, 0.5, 0.1, 0.78)],
		["water"] = [new(Wave.Noise, 500, 1800, 0.8, 0.13)],
		["stop"] = [new(Wave.Noise, 1500, 150, 0.6, 0.12), new(Wave.Square, 98, 82, 0.3, 0.06)],
		["hiss"] = [new(Wave.Noise, 4200, 2600, 0.5, 0.06)],
		["bell"] = [new(Wave.Sine, 1046, 1046, 0.7, 0.14), new(Wave.Sine, 2093, 2093, 0.35, 0.05)],
		["save"] = [new(Wave.Sine, 392, 392, 0.3, 0.13), new(Wave.Sine, 523, 523, 0.45, 0.13, 0.13), new(Wave.Sine, 659, 659, 0.6, 0.12, 0.26)],
		["item"] = [new(Wave.Triangle, 330, 330, 0.3, 0.14), new(Wave.Triangle, 440, 440, 0.3, 0.14, 0.14), new(Wave.Triangle, 554, 554, 0.3, 0.14, 0.28), new(Wave.Triangle, 659, 659, 0.8, 0.15, 0.42)],
	};

	// 曲子彼此的響度、開頭的停頓都做在檔案裡，這裡只有兩個總音量，再乘上設定裡的 0–10
	const float MusicDb = -8;
	const float SoundDb = 6;
	const int Rate = 22050;

	internal readonly Dictionary<string, AudioStreamWav> Made = [];
	internal readonly AudioStreamPlayer[] Players = new AudioStreamPlayer[12];
	readonly AudioStreamPlayer _piano = new();
	string _song = "";
	bool _fleeing; // 上一格在逃水
	double _gain;
	Task _task;

	public override void _Ready()
	{
		for (var i = 0; i < Players.Length; i++)
		{
			Players[i] = new AudioStreamPlayer();
			AddChild(Players[i]);
		}
		AddChild(_piano);
		// 全部合成要一陣子，放到背景做，遊戲才不會卡；玩家還在看標題時就做好了
		_task = Task.Run(() =>
		{
			foreach (var (id, tones) in Sounds)
			{
				var wav = Make(tones);
				Callable.From(() => Made[id] = wav).CallDeferred();
			}
		});
	}

	public override void _ExitTree() => _task.Wait();

	public void Play(string id)
	{
		if (!Made.TryGetValue(id, out var wav))
			return;
		foreach (var p in Players)
			if (!p.Playing)
			{
				p.Stream = wav;
				p.VolumeLinear = Mathf.DbToLinear(SoundDb) * Settings.Now.Sound / 10;
				p.Play();
				return;
			}
	}

	// 現在該放哪一首，空的就是安靜。由上往下，第一個符合的算數
	static string Pick(Game g)
	{
		if (g == null || g.Mode == Mode.Tell && g.Scene == Scene.Intro)
			return "title";
		if (g.Ending == Ending.Shut)
			return "";
		if (g.Day != null)
		{
			if (g.Day.N == 3 || g.Day.State != DayState.None) // 第三天、掛上鉤子熄燈
				return "";
			return g.Day.N < 10 ? "night" : "title";
		}
		if (g.Taken.Contains("found"))
			return "ending";
		if (g.Taken.Contains("flee"))
			return g.Taken.Contains("out") ? "" : "flee";
		if (g.Boss != null)
			return g.Boss.State is BossState.Sleep or BossState.Dying ? "" : "boss";
		if (g.Valve?.State == ValveState.Pull)
			return "bottom";
		if (g.Room.Id is "tap" or "brush") // 要聽敲管子
			return "";
		return g.Room.Look switch
		{
			"plant" => "works",
			"dorm" => g.Taken.Contains("lever") ? "dorm" : "",
			"vein" or "still" => "vein",
			_ => "",
		};
	}

	// 每一格叫一次，標題畫面也要（g 是 null）。先淡出，再從頭放下一首
	public void Music(Game g, double dt)
	{
		var fleeing = g?.Flee != null;
		if (fleeing && !_fleeing) // 髒水開始漲上來，要聽得到
			Play("water");
		_fleeing = fleeing;
		var want = Pick(g);
		if (_song == "ending" && want == "night" && _piano.Playing)
			want = "ending"; // 後半句講完，才換夜班
		var goal = 1.0;
		var secs = 0.4;
		if (want != _song)
		{
			goal = 0;
			secs = _song switch { "" => 0.01, "flee" => 0.05, "boss" => 0.8, _ => 2.5 };
		}
		else if (g?.Room.Look == "still" && !g.World.Flow)
			goal = 0; // 死水段水停，琴也停
		else if (g?.Mode is Mode.Pause or Mode.Map)
			goal = 0.4;
		_gain = Mathf.MoveToward(_gain, goal, dt / secs);
		if (want != _song && _gain == 0)
		{
			_song = want;
			_gain = 1;
			_piano.Stop();
			if (want != "")
			{
				var song = GD.Load<AudioStreamOggVorbis>($"res://music/{want}.ogg");
				song.Loop = want != "ending";
				_piano.Stream = song;
				_piano.Play();
			}
		}
		_piano.VolumeLinear = (float)_gain * Mathf.DbToLinear(MusicDb) * Settings.Now.Music / 10;
	}

	public static void Toggle() => AudioServer.SetBusMute(0, !AudioServer.IsBusMute(0));

	internal static AudioStreamWav Make(Tone[] tones)
	{
		var secs = 0.0;
		foreach (var t in tones)
			secs = Math.Max(secs, t.Secs + t.Wait);
		var mix = new double[(int)(secs * Rate) + 1];
		foreach (var t in tones)
		{
			var start = (int)(t.Wait * Rate);
			var n = (int)(t.Secs * Rate);
			var turn = 0.0; // 波形走到哪裡，0 到 1
			var low = 0.0;
			for (var i = 0; i < n; i++)
			{
				var hz = t.From * Math.Pow(t.To / t.From, (double)i / n);
				if (t.Wave == Wave.Noise) // 雜訊過一層低通，頻率就是切在哪裡
					low += (Random.Shared.NextDouble() * 2 - 1 - low) * (1 - Math.Exp(-Math.Tau * hz / Rate));
				var v = t.Wave switch
				{
					Wave.Sine => Math.Sin(turn * Math.Tau),
					Wave.Triangle => 1 - 4 * Math.Abs(turn - 0.5),
					Wave.Square => turn < 0.5 ? 1 : -1,
					Wave.Sawtooth => turn * 2 - 1,
					_ => low * 1.6,
				};
				turn = (turn + hz / Rate) % 1;
				// 一下子衝到最大聲，再慢慢小下去
				var amp = t.Volume * (i < 176 ? i / 176.0 : Math.Pow(0.0001 / t.Volume, (double)(i - 176) / Math.Max(1, n - 176)));
				mix[start + i] += v * amp * 0.7;
			}
		}
		var bytes = new byte[mix.Length * 2];
		for (var i = 0; i < mix.Length; i++)
			BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), (short)(Math.Clamp(mix[i], -1, 1) * 32767));
		return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = bytes };
	}
}
