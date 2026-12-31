using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
// 把規則、畫面、聲音、鍵盤和手把接起來。預設的按鍵在 專案設定 > 輸入對應 裡改，玩家自己換的在 Settings.cs。

public partial class Main : Node
{
	const string SavePath = "user://save.json";
	// 輸入對應裡的名字就是列舉的小寫：left、jump、dash…
	static readonly (StringName Action, Keys Key)[] Actions = [.. Enum.GetValues<Keys>().Where(k => k != Keys.None).Select(k => ((StringName)k.ToString().ToLowerInvariant(), k))];

	public Game Game;
	Keys _tapped; // 按得很快、不到一格畫面就放開的鍵，也要算到
	Keys _stick; // 左類比上一格算是按著哪邊
	readonly HashSet<(int Device, JoyAxis Axis)> _pushed = []; // 已經推過一半的類比和扳機
	bool _saveFailed; // 還沒跟玩家說
	bool _away; // 切到別的視窗了
	RoomView _roomView;
	Hud _hud;
	Sound _sound;

	public override void _Ready()
	{
		_roomView = GetNode<RoomView>("RoomView");
		_hud = GetNode<Hud>("Hud");
		_sound = GetNode<Sound>("Sound");
		_hud.HasSave = ReadSave() != null;
		Settings.Load();
		Input.MouseMode = Input.MouseModeEnum.Hidden; // 用不到滑鼠，指標停在畫面上很礙眼
		Input.IgnoreJoypadOnUnfocusedApplication = true;
		Input.JoyConnectionChanged += PadChanged;
		// 選過語言就照選的，沒選過跟著系統：中文的用中文，其他都用英文
		TranslationServer.SetLocale((Settings.Now.Language ?? OS.GetLocaleLanguage()) == "zh" ? "zh" : "en");
		// 螢幕放不下整個視窗，就縮成兩倍放中間
		var screen = DisplayServer.ScreenGetUsableRect();
		var window = GetWindow();
		var size = window.GetSizeWithDecorations();
		if (size.X > screen.Size.X || size.Y > screen.Size.Y)
		{
			window.Size = new Vector2I(960, 540);
			window.Position = screen.Position + (screen.Size - window.Size) / 2;
		}
	}

	static void SwapLanguage()
	{
		Settings.Now.Language = TranslationServer.GetLocale() == "zh" ? "en" : "zh";
		TranslationServer.SetLocale(Settings.Now.Language);
		Settings.Now.Save();
	}

	// 沒有存檔是 null
	static Save ReadSave() => FileAccess.FileExists(SavePath) ? Save.Read(FileAccess.GetFileAsString(SavePath)) : null;

	// 先寫到旁邊再換過去，寫到一半當掉也不會把舊的弄壞
	public static bool Write(string path, string text)
	{
		using (var file = FileAccess.Open(path + ".new", FileAccess.ModeFlags.Write))
			if (file == null || !file.StoreString(text))
				return false;
		// 硬碟滿了，要到關檔那一刻才會寫不進去，所以讀回來看
		if (FileAccess.GetFileAsString(path + ".new") != text)
			return false;
		return DirAccess.RenameAbsolute(path + ".new", path) == Error.Ok;
	}

	public override void _UnhandledInput(InputEvent e)
	{
		if (e is InputEventJoypadMotion m) // 推著的時候一直有事件，推過一半的那一下才算
		{
			if (!e.IsPressed())
				_pushed.Remove((m.Device, m.Axis));
			else if (!_pushed.Add((m.Device, m.Axis)))
				return;
		}
		if (!e.IsPressed() || e is InputEventMouse or InputEventScreenTouch)
			return;
		Settings.UsePad = e is not InputEventKey;
		if (_hud.Tuning)
			_hud.Tune(e);
		else if (!e.IsEcho())
			Press(e);
	}

	void Press(InputEvent e)
	{
		bool Is(string action) => e.IsActionPressed(action);
		if (Game == null && Is("ui_accept"))
			Start(ReadSave());
		else if (Game == null && Is("restart"))
		{
			if (_hud.HasSave && !_hud.Sure)
				_hud.Sure = true; // 會丟掉舊進度，再按一次才算
			else
				Start(null);
		}
		else if (Game == null && Is("language"))
			SwapLanguage();
		else if (Game is null or { Mode: Mode.Pause } && Is("settings"))
			_hud.OpenSettings();
		else if (Is("mute"))
			Sound.Toggle();
		else if (Is("fullscreen"))
		{
			var full = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
			DisplayServer.WindowSetMode(full ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
		}
		else if (Game != null)
			foreach (var (action, key) in Actions)
				if (Is(action))
					_tapped |= key;
	}

	// 正在用的手把斷線：先暫停，提示換回鍵盤
	void PadChanged(long device, bool connected)
	{
		_pushed.Clear();
		if (connected || !Settings.UsePad)
			return;
		Settings.UsePad = false;
		Rest();
	}

	// 左類比。推得夠遠才算；上下要明顯偏過去才算，走路時往斜上推才不會一直「使用」
	Keys AddStick(Keys held)
	{
		var v = Input.GetVector("stick_left", "stick_right", "stick_up", "stick_down", Settings.Now.Dead());
		var (x, y) = (Math.Abs(v.X), Math.Abs(v.Y));
		var (side, tall) = (v.X < 0 ? Keys.Left : Keys.Right, v.Y < 0 ? Keys.Up : Keys.Down);
		// 離正上方 30 度以內才算上，算了以後偏到 45 度才放掉，停在邊緣才不會一直跳
		_stick = (x > y * 0.4 ? side : Keys.None) | (y > x * ((_stick & tall) != 0 ? 1 : 1.73) ? tall : Keys.None);
		held |= _stick;
		// 按衝刺的時候放寬：往斜上推就往上噴。只當作本來就按著，不算剛按下去，才不會順便「使用」
		if (tall == Keys.Up && y > x * 0.5 && (held & Keys.Dash) != 0 && (held & Keys.Up) == 0)
		{
			held |= Keys.Up;
			Game.Prev |= Keys.Up;
		}
		return held;
	}

	public void Start(Save save)
	{
		Game = new Game(save) { Prev = ~Keys.None }; // 在標題按著的鍵，不算剛按下去
		_roomView.Game = Game;
		_hud.Game = Game;
	}

	public override void _Notification(int what)
	{
		if (what == NotificationApplicationFocusOut)
			_away = true;
		else if (what == NotificationApplicationFocusIn)
			_away = false;
	}

	void Rest()
	{
		if (Game?.Mode != Mode.Play)
			return;
		Game.Mode = Mode.Pause;
		Game.ModeT = 0;
		_tapped = Keys.None; // 切走前按的不算，不然會自己解除暫停
	}

	public override void _PhysicsProcess(double delta)
	{
		_sound.Music(Game, delta); // 標題畫面也有音樂
		if (_away) // 每一格都看：倒下時切走的，重生以後也要停
			Rest();
		if (_hud.Tuning && Game != null)
			Game.Prev = ~Keys.None; // 關掉設定時還按著的鍵，不算剛按下去
		if (Game == null || _hud.Tuning || _roomView.Busy) // 轉場時規則停住，按的鍵留到轉完
			return;
		Game.Prev &= ~_tapped; // 轉場時放掉又按的，也算新按一次
		var held = _tapped;
		_tapped = Keys.None;
		foreach (var (action, key) in Actions)
			if (Input.IsActionPressed(action))
				held |= key;
		Game.Update(AddStick(held), delta);
		foreach (var s in Game.Sounds.Distinct())
			_sound.Play(s);
		Game.Sounds.Clear();
		_roomView.AddBits();
		if (Game.SaveNow)
		{
			Game.SaveNow = false;
			_saveFailed = !Write(SavePath, Game.SaveData().Write());
		}
		if (_saveFailed && Game.Mode == Mode.Play) // 講故事時說的話看不到，等回到玩的時候
		{
			_saveFailed = false;
			Game.Say("存不了檔，關掉遊戲進度會不見。", 5);
		}
	}
}
