using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

// 玩家的設定：語言、音量、搖桿、按鍵。存在 settings.json。畫面上的鍵叫什麼名字，也只在這裡決定
public class Settings
{
	const string Path = "user://settings.json", OldLanguage = "user://language.txt";
	static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
	// 可以換鍵的動作，名字跟輸入對應裡一樣。最後兩個只有鍵盤有
	public static readonly string[] Actions = ["left", "right", "up", "down", "jump", "attack", "dash", "cover", "voice", "map", "pause", "mute", "fullscreen"];

	public static Settings Now = new();
	public static bool UsePad; // 現在用的是手把

	public string Language { get; set => field = value is "zh" or "en" ? value : null; } // 沒選過是 null
	public int Music { get; set => field = Math.Clamp(value, 0, 10); } = 10;
	public int Sound { get; set => field = Math.Clamp(value, 0, 10); } = 10;
	public int Stick { get; set => field = Math.Clamp(value, 1, 10); } = 5;
	// 動作 → 鍵，不會重複。鍵盤是鍵的位置；手把是按鈕編號，扳機是 100 加軸的編號
	public Dictionary<string, int> Keyboard { get; set; }
	public Dictionary<string, int> Pad { get; set; }

	// 左類比推超過多少才算：1 要推 0.78，5 是一半，10 只要 0.15
	public float Dead() => 0.15f + (10 - Stick) * 0.07f;

	// 沒有檔、讀不懂，就用預設
	public static void Load()
	{
		try
		{
			Now = JsonSerializer.Deserialize<Settings>(FileAccess.GetFileAsString(Path), Json) ?? new();
		}
		catch (JsonException)
		{
			Now = new();
		}
		Now.Apply();
		if (!FileAccess.FileExists(OldLanguage)) // 上一版語言另外存一個檔，併進來
			return;
		Now.Language = FileAccess.GetFileAsString(OldLanguage).Trim();
		if (Now.Save())
			DirAccess.RemoveAbsolute(OldLanguage);
	}

	// 寫不了就只有這一次有效
	public bool Save() => Main.Write(Path, JsonSerializer.Serialize(this, Json));

	public static void Reset()
	{
		Now = new() { Language = Now.Language };
		Now.Apply();
	}

	// 換鍵。跟別的動作撞到就互換，所以每個動作一定都有鍵。swapped 是被換掉的那個動作。不能用的鍵回傳 false
	public bool Bind(string action, InputEvent e, out string swapped)
	{
		var pad = e is not InputEventKey;
		var (map, code) = (pad ? Pad : Keyboard, Code(e));
		swapped = map.FirstOrDefault(m => m.Value == code && m.Key != action).Key;
		if (Label(pad, code) == "" || !map.ContainsKey(action))
			return false;
		if (swapped != null)
			map[swapped] = map[action];
		map[action] = code;
		Apply();
		return true;
	}

	// 把按鍵放進輸入對應，設定的排第一個。專案裡的備用鍵（Z、J、Tab…）沒被別的動作拿走就還能用
	void Apply()
	{
		InputMap.LoadFromProjectSettings();
		Keyboard = Check(Keyboard, false);
		Pad = Check(Pad, true);
		foreach (var action in Actions)
		{
			var spare = InputMap.ActionGetEvents(action).Where(e => e is InputEventKey).Skip(1).Where(e => !Keyboard.ContainsValue(Code(e))).ToList();
			InputMap.ActionEraseEvents(action);
			Input.ActionRelease(action); // 換鍵時按著的，放開就對不到了，不先放掉會一直按著
			InputMap.ActionAddEvent(action, new InputEventKey { Device = -1, PhysicalKeycode = (Key)Keyboard[action] });
			foreach (var e in spare)
				InputMap.ActionAddEvent(action, e);
			if (Pad.TryGetValue(action, out var code))
				InputMap.ActionAddEvent(action, code < 100 ? new InputEventJoypadButton { Device = -1, ButtonIndex = (JoyButton)code } : new InputEventJoypadMotion { Device = -1, Axis = (JoyAxis)(code - 100), AxisValue = 1 });
		}
	}

	// 補齊每個動作的鍵。檔案裡沒寫、不認得的用預設；補完還有兩個一樣，就全部用預設
	static Dictionary<string, int> Check(Dictionary<string, int> read, bool pad)
	{
		Dictionary<string, int> all = [], first = [];
		foreach (var action in Actions)
			if (InputMap.ActionGetEvents(action).FirstOrDefault(e => e is InputEventKey != pad) is { } e)
			{
				first[action] = Code(e);
				all[action] = read != null && read.TryGetValue(action, out var code) && Label(pad, code) != "" ? code : first[action];
			}
		return all.Values.Distinct().Count() == all.Count ? all : first;
	}

	static int Code(InputEvent e) => e switch
	{
		InputEventKey k => (int)k.PhysicalKeycode,
		InputEventJoypadButton b => (int)b.ButtonIndex,
		InputEventJoypadMotion m => 100 + (int)m.Axis,
		_ => -1,
	};

	// ---- 鍵的名字 ----

	// 手把的按鈕是 font/pad.png 裡的字，照編號排：A B X Y 檢視 主選單 選單 LS RS LB RB 上下左右
	static readonly string[] PadNames = ["Ⓐ", "Ⓑ", "Ⓧ", "Ⓨ", "⧉", "", "☰", "\uE004", "\uE005", "\uE000", "\uE001", "\uE006", "\uE007", "\uE008", "\uE009"];
	static readonly Dictionary<Key, string> KeyNames = new()
	{
		[Key.Space] = "空白鍵", [Key.Left] = "←", [Key.Right] = "→", [Key.Up] = "↑", [Key.Down] = "↓", [Key.Escape] = "Esc", [Key.Tab] = "Tab", [Key.Enter] = "Enter",
		[Key.Shift] = "Shift", [Key.Ctrl] = "Ctrl", [Key.Alt] = "Alt", [Key.Backspace] = "Bksp", [Key.Insert] = "Ins", [Key.Delete] = "Del",
		[Key.Home] = "Home", [Key.End] = "End", [Key.Pageup] = "PgUp", [Key.Pagedown] = "PgDn",
	};

	// 這個動作的鍵，設定的排第一個。手把沒有的動作是空的
	public static string[] Names(string action, bool pad) => [.. InputMap.ActionGetEvents(action).Where(e => e is InputEventKey != pad).Select(e => Label(pad, Code(e)))];

	// 提示裡寫的鍵，跟著現在用的裝置。用手把時方向都寫箭頭，因為左類比一直都能用
	public static string Name(string action) => UsePad && Array.IndexOf(Actions, action) is >= 0 and < 4 and var i ? "←→↑↓"[i].ToString() : Names(action, UsePad).FirstOrDefault("");

	// 空的是不能拿來設定的鍵
	static string Label(bool pad, int code)
	{
		if (pad)
			return code switch
			{
				100 + (int)JoyAxis.TriggerLeft => "\uE002",
				100 + (int)JoyAxis.TriggerRight => "\uE003",
				>= 0 and < 100 => PadNames.ElementAtOrDefault(code) is { Length: > 0 } name ? name : $"#{code}",
				_ => "",
			};
		var key = (Key)code;
		if (key is > Key.Space and <= Key.Asciitilde) // 有字的鍵，照玩家的鍵盤排列寫。排列上不是一般字母、數字的，寫美式鍵盤的
			return ((char)(DisplayServer.KeyboardGetKeycodeFromPhysical(key) is > Key.Space and <= Key.Z and var here ? here : key)).ToString();
		if (key is >= Key.F1 and <= Key.F12)
			return "F" + (key - Key.F1 + 1);
		if (key is >= Key.KpMultiply and <= Key.Kp9)
			return "Num" + "*/-.+0123456789"[(int)(key - Key.KpMultiply)];
		return TranslationServer.Translate(KeyNames.GetValueOrDefault(key, ""));
	}
}
