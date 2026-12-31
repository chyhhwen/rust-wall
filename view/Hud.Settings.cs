using System;
using System.Linq;
using Godot;
using static Godot.HorizontalAlignment;
using static Sprites;

// 設定和按鍵兩頁紙，標題和暫停都進得來。這裡認的是 Godot 內建的 ui_*，玩家怎麼改按鍵都操作得了
public partial class Hud
{
	static readonly string[] Rows = ["音樂", "音效", "搖桿靈敏度", "按鍵", "全部還原", "返回"];
	const int Stick = 2, KeysRow = 3, ResetRow = 4; // 到靈敏度為止的三列是可以調的
	static readonly string[] KeyRows = ["往左", "往右", "使用", "從平台往下", "跳", "攻擊", "衝刺", "遮燈", "放燈裡的話", "地圖", "暫停遊戲", "靜音", "全螢幕"]; // 跟 Settings.Actions 同順序
	static readonly string[] Ways = ["ui_up", "ui_down", "ui_left", "ui_right"];
	static readonly string[][] Wheel = [
		["...KKKKK...", "..KbbbbbK..", ".KbKKbKKbK.", "KbKKKbKKKbK", "KbKKKbKKKbK", "KbbbbBbbbbK", "KbKKKbKKKbK", "KbKKKbKKKbK", ".KbKKbKKbK.", "..KbbbbbK..", "...KKKKK..."],
		["...KKKKK...", "..KbbbbbK..", ".KbbKKKbbK.", "KbKbbKbbKbK", "KbKKbbbKKbK", "KbKKbBbKKbK", "KbKKbbbKKbK", "KbKbbKbbKbK", ".KbbKKKbbK.", "..KbbbbbK..", "...KKKKK..."]];

	public bool Tuning { get; private set; } // 設定開著，規則先停住
	Sound _sound;
	bool _keysPage, _sure, _asking, _refused; // 在按鍵頁；還原按過一次；正在等新的鍵；剛按的那個不能用
	int _row, _key, _column; // 主頁第幾列；按鍵頁第幾列、哪一欄（1 是手把）
	string _way; // 按著不放的方向
	double _again; // 再多久動下一格
	string _note, _swapped; // 說明那一行；剛被換掉的動作
	double _noteLeft, _swapT, _nudgeT;
	int _nudge; // 箭頭往哪邊跳

	public void OpenSettings()
	{
		(Tuning, _keysPage, _asking, _row) = (true, false, false, 0);
		Forget();
	}

	void Forget() => (_sure, _note, _swapped, _way) = (false, null, null, null);

	void Note(string note, double secs) => (_note, _noteLeft) = (note, secs);

	public void Tune(InputEvent e)
	{
		if (e.IsEcho() || _slide != Slide.None) // 紙在動的時候不收
			return;
		if (_asking)
			Ask(e);
		else if (e.IsActionPressed("ui_cancel"))
			Back();
		else if (e.IsActionPressed("ui_accept"))
			Choose();
		else if (Ways.FirstOrDefault(w => e.IsActionPressed(w)) is { } way)
		{
			Move(way);
			(_way, _again) = (way, 0.35);
		}
	}

	void MoveSettings(double dt)
	{
		_swapT += dt;
		_nudgeT += dt;
		_noteLeft -= dt;
		if (_noteLeft < 0)
			_note = null;
		if (_way == null || !Input.IsActionPressed(_way))
			_way = null;
		else if ((_again -= dt) < 0) // 按著不放就一直動
		{
			_again += 0.08;
			Move(_way);
		}
	}

	void Back()
	{
		Tuning = _keysPage; // 按鍵頁先回到主頁
		_dim = !Tuning && Game != null;
		_keysPage = false;
		Forget();
	}

	void Choose()
	{
		if (_keysPage)
			(_asking, _refused, _way) = (true, false, null);
		else if (_row == KeysRow)
		{
			Forget();
			(_keysPage, _key, _column) = (true, 0, Settings.UsePad ? 1 : 0);
		}
		else if (_row == ResetRow && !_sure)
			(_sure, _note) = (true, null);
		else if (_row == ResetRow)
		{
			_sure = false;
			Settings.Reset();
			Changed();
			Note("都還原了", 1.5);
		}
		else if (_row > ResetRow)
			Back();
	}

	void Changed()
	{
		Words.Clear(); // 提示裡的鍵可能換了
		Settings.Now.Save();
	}

	void Move(string way)
	{
		var step = way is "ui_up" or "ui_left" ? -1 : 1;
		if (way is "ui_left" or "ui_right")
		{
			if (_keysPage)
				GoColumn(step < 0 ? 0 : 1);
			else if (_row <= Stick)
				Turn(step);
			return;
		}
		(_sure, _note, _swapped) = (false, null, null);
		if (_keysPage)
		{
			_key = (_key + step + KeyRows.Length) % KeyRows.Length;
			GoColumn(_column);
		}
		else
			_row = (_row + step + Rows.Length) % Rows.Length;
	}

	// 靜音和全螢幕沒有手把鈕，過不去
	void GoColumn(int column)
	{
		_column = Settings.Now.Pad.ContainsKey(Settings.Actions[_key]) ? column : 0;
		if (_column == 1 && _key < 4)
			Note("左邊的搖桿一直都能用", 2);
	}

	static int Value(int row) => row == 0 ? Settings.Now.Music : row == 1 ? Settings.Now.Sound : Settings.Now.Stick;

	void Turn(int step)
	{
		var was = Value(_row);
		if (_row == 0)
			Settings.Now.Music += step;
		else if (_row == 1)
			Settings.Now.Sound += step;
		else
			Settings.Now.Stick += step;
		if (_row < Stick)
			AudioServer.SetBusMute(0, false); // 靜音的時候來調音量，不打開會以為壞了。已經是 10 再往上按也算
		if (Value(_row) == was)
			return;
		(_nudge, _nudgeT) = (step, 0);
		if (_row == 1)
			_sound.Play("clank");
		Changed();
	}

	// 等新的鍵。Esc 和 ☰ 是不改，兩個都認，手把被拔掉也出得來；只有「暫停」可以設成它們
	void Ask(InputEvent e)
	{
		var action = Settings.Actions[_key];
		var mine = e is InputEventKey == (_column == 0);
		var leave = e is InputEventKey { PhysicalKeycode: Key.Escape } or InputEventJoypadButton { ButtonIndex: JoyButton.Start };
		if (leave && !(mine && action == "pause"))
			_asking = false;
		if (!_asking || !mine || e is InputEventJoypadMotion { Axis: < JoyAxis.TriggerLeft }) // 類比不能當按鈕
			return;
		_refused = !Settings.Now.Bind(action, e, out _swapped);
		if (_refused)
			return;
		_asking = false;
		_swapT = 0;
		_sound.Play("clank");
		Changed();
		if (_swapped != null)
			Note(T("跟「%s」互換了").Replace("%s", T(KeyRows[Array.IndexOf(Settings.Actions, _swapped)])), 2);
	}

	// ---- 畫 ----

	void DrawSettings()
	{
		Paper();
		Text("設定", W / 2, 34, Ink, Center, 2);
		Bar(180, 53, 120, 1, new Color(InkSoft, 0.6f));
		for (var i = 0; i < Rows.Length; i++)
		{
			var y = 72 + i * 26;
			if (i == _row)
			{
				Panel(106, y - 11, 288, 22, true);
				Put(_on, "hud_cell", 120, y + 8);
			}
			Text(Rows[i], 134, y, Ink);
			if (i <= Stick)
				DrawGauge(y, Value(i), i == _row, i == Stick ? 1 : 0);
			else if (i == _row && i <= ResetRow)
				Text("→", 382, y, RustInk, Center);
		}
		var note = _note ?? (_sure ? "再按一次，音量、靈敏度、按鍵都回到一開始" : _row == Stick ? "數字越大，輕輕推就會動" : "");
		Text(note, W / 2, 226, RustInk, Center);
		Text(_row <= Stick ? "← → 調整　　{ui_cancel} 返回" : "{ui_accept} 選這個　　{ui_cancel} 返回", W / 2, 245, InkSoft, Center);
	}

	// 一根橫的水管，水灌到哪就是多少，手輪停在那裡
	void DrawGauge(double y, int v, bool here, int least)
	{
		const int left = 242, one = 11;
		Bar(left - 1, y - 4, 112, 9, Ink);
		Bar(left, y - 3, 110, 7, Pale);
		Bar(left, y - 3, one * v, 7, MachineOn);
		Bar(left, y - 2, one * v, 1, ShaftClear);
		foreach (var x in new[] { left - 5, left + 111 })
		{
			Bar(x, y - 6, 4, 13, Ink);
			Bar(x + 1, y - 5, 2, 11, MarkTones['b']);
			Bar(x + 1, y + 2, 2, 4, MarkTones['B']);
		}
		for (var k = 0; k <= 10; k++)
			Bar(left + one * k - k / 10, y + 6, 1, k % 5 == 0 ? 4 : 2, InkSoft);
		DrawMark(Wheel[v % 2], left + one * v, y);
		Text($"{v}", 388, y, Ink, Right);
		if (!here)
			return;
		var hop = !_calm && _nudgeT < 0.1 ? _nudge * 2 : 0;
		if (v > least)
			Text("←", 228 + Math.Min(hop, 0), y, RustInk, Center);
		if (v < 10)
			Text("→", 366 + Math.Max(hop, 0), y, RustInk, Center);
	}

	void DrawKeys()
	{
		Paper();
		Text("按鍵", 134, 31, Ink, Left, 2);
		Text("鍵盤", 257, 40, InkSoft, Center);
		Text("手把", 350, 40, InkSoft, Center);
		Bar(134, 49, 258, 1, new Color(InkSoft, 0.6f));
		var blink = _calm ? _swapT < 1 : _swapT < 0.6 && _swapT % 0.3 < 0.15; // 被換掉的那一格閃兩下
		for (var i = 0; i < KeyRows.Length; i++)
		{
			var y = 57 + i * 14;
			if (i == _key)
				Put(_on, "hud_cell", 120, y + 8);
			Text(KeyRows[i], 134, y, Ink);
			for (var x = 138 + Px(Wide(KeyRows[i])); x < 212; x += 4)
				Bar(x, y + 4, 1, 1, Shelf);
			for (var pad = 0; pad < 2; pad++)
			{
				var here = i == _key && pad == _column;
				if (here && !_asking || pad == _column && blink && Settings.Actions[i] == _swapped)
					Panel(pad == 0 ? 214 : 308, y - 7, pad == 0 ? 86 : 84, 17, true);
				DrawKeyNames(Settings.Names(Settings.Actions[i], pad == 1), pad == 0 ? 257 : 350, y);
			}
		}
		if (_asking)
			DrawAsk();
		else
			Text(_note ?? "← → 換欄　　{ui_accept} 改　　{ui_cancel} 返回", W / 2, 245, _note != null ? RustInk : InkSoft, Center);
	}

	// 設定的那個鍵，後面淡一點的是備用的
	void DrawKeyNames(string[] names, double x, double y)
	{
		if (names.Length == 0)
			Bar(x - 4, y, 9, 1, Shelf);
		x -= (names.Sum(n => Wide(n)) + 8 * (names.Length - 1)) / 2;
		foreach (var name in names)
		{
			Text(name, x, y, name == names[0] ? Ink : InkSoft);
			x += Wide(name) + 8;
		}
	}

	// 旁邊都暗下來，只有要改的那一格亮著
	void DrawAsk()
	{
		var y = 57 + _key * 14;
		var (x, w) = _column == 0 ? (208, 98) : (302, 96);
		Shade(0.45);
		Panel(x, y - 13, w, 26);
		Text(_column == 0 ? "按新的鍵" : "按新的鈕", x + w / 2, y, RustInk, Center);
		Put(_on, "hud_cell", 120, y + 8, _calm ? 0 : (int)(_t / 0.4) % 2);
		var ask = _refused ? T("這個鍵不能用，換一個") : T(_column == 0 ? "%s：按一下想用的鍵" : "%s：按一下想用的鈕").Replace("%s", T(KeyRows[_key]));
		if (Settings.Actions[_key] != "pause" || Settings.UsePad != (_column == 1)) // 「暫停」按 Esc 就是設成 Esc
			ask += T(Settings.UsePad ? "　　☰ 不改" : "　　Esc 不改");
		var wide = Wide(ask) + 28;
		Panel(W / 2 - wide / 2, 234, wide, 22);
		Text(ask, W / 2, 245, Ink, Center);
	}
}
