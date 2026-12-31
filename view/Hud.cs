using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using static Godot.HorizontalAlignment;
using static Sprites;

// 介面：電量、提示、跳出來的框和標題。整張的紙和過場在 Hud.Paper.cs，地圖在 Hud.Map.cs，設定在 Hud.Settings.cs
public partial class Hud : Node2D
{
	const int W = 480, H = 270;
	// 介面是設計圖的紙：米色方格紙、棕色框、深棕的字
	static readonly Color Black = new("#1c1613");
	static readonly Color Pale = new("#fbf3db"), Soft = new("#cbb794"); // 寫在暗的地方
	static readonly Color Ink = new("#3a2115"), InkSoft = new("#7a6047"); // 寫在紙上
	static readonly Color Glow = new("#ffe594"), Halo = new("#f5b93e"), Amber = new("#efb544");
	static readonly Color Rust = new("#c4512a"), RustInk = new("#9c3f1a"), RustLit = new("#e98a56"), Red = new("#d0432a");
	static readonly Color Tan = new(0.87f, 0.81f, 0.72f); // 玩的時候的小紙條，暗一點才不會搶
	static readonly Color MachineOn = new("#466c72"), Dawn = new("#d9952f"), InkBlue = new("#2a5a78"), Shelf = new("#a5865f");
	static readonly Font Cubic = GD.Load<Font>("res://font/Cubic_11.ttf");
	const int Size = 12; // 這套字型的一格剛好是 12 級，要大就整數倍
	static readonly Rect2 Border = new(0, 0, 24, 24); // 紙框的圖，四個角各 7 像素不變形
	static readonly Vector2 Corner = new(7, 7);

	public Game Game;
	public bool HasSave;
	public bool Sure; // 標題上按過一次重新開始，再按一次才真的重來
	double _t;
	RoomView _view;
	Node2D _box;
	CanvasItem _on; // 現在畫在哪一張上面

	public override void _Ready()
	{
		_view = GetNode<RoomView>("../RoomView");
		_sound = GetNode<Sound>("../Sound");
		Cubic.Fallbacks = [GD.Load<Font>("res://font/pad.png")]; // 手把的按鈕也是字
		_calm = DisplayServer.AccessibilityShouldReduceAnimation() == 1;
		_sheet = Layer(1, DrawSheet);
		_gone = Layer(2, DrawSheet);
		_box = Layer(3, _ => DrawPopup());
	}

	// Cubic 是 static 的，關遊戲時比畫面晚收，不先放開的話 Godot 會說 pad.png 的圖沒還
	public override void _ExitTree()
	{
		using var pad = Cubic.Fallbacks[0];
		Cubic.Fallbacks = [];
	}

	Node2D Layer(int z, Action<Node2D> draw)
	{
		var node = new Node2D { ZIndex = z };
		node.Draw += () =>
		{
			_on = node;
			draw(node);
		};
		AddChild(node);
		return node;
	}

	public override void _Process(double delta)
	{
		_t += delta;
		if (_locale != TranslationServer.GetLocale() || _forPad != Settings.UsePad)
		{
			(_locale, _forPad) = (TranslationServer.GetLocale(), Settings.UsePad);
			Words.Clear();
		}
		if (Game != null && _view.Held) // 刷子還在蓋，介面也停在上一間
			return;
		MoveSettings(delta);
		TurnPages(delta);
		if (_leaf == null || _slide == Slide.In) // 整張紙蓋著的時候，後面不用畫
			QueueRedraw();
		if (Game != null)
		{
			MoveName(delta);
			MovePopup(delta);
		}
	}

	// ---- 字 ----

	static readonly Dictionary<string, string> Words = []; // 查過的翻譯，鍵已經代進去了
	static string _locale = "";
	static bool _forPad;

	static bool Chinese => _locale.StartsWith("zh");

	// 規則吐的都是中文，要畫的時候才翻。沒有對到就是原文。{jump} 這種換成現在的鍵
	static string T(string s)
	{
		if (!Words.TryGetValue(s, out var t))
			Words[s] = t = Regex.Replace(TranslationServer.Translate(s), @"\{(\w+)\}", m => Settings.Name(m.Groups[1].Value));
		return t;
	}

	// 先翻格式，再把數字代進去
	static string Fill(string format, params int[] numbers)
	{
		var s = T(format);
		foreach (var n in numbers)
		{
			var at = s.IndexOf("%d", StringComparison.Ordinal);
			s = s[..at] + n + s[(at + 2)..];
		}
		return s;
	}

	static float Wide(string s, int big = 1, Font font = null) => (font ?? Cubic).GetStringSize(T(s), Left, -1, Size * big).X;

	// y 是字的中線
	public static void Text(CanvasItem on, string s, double x, double y, Color color, HorizontalAlignment align = Left, int big = 1, Font font = null)
	{
		if (align != Left)
			x -= Wide(s, big, font) * (align == Right ? 1 : 0.5);
		on.DrawString(font ?? Cubic, new Vector2(Px(x), Px(y) + 5 * big), T(s), Left, -1, Size * big, color);
	}

	void Text(string s, double x, double y, Color color, HorizontalAlignment align = Left, int big = 1, Font font = null) => Text(_on, s, x, y, color, align, big, font);

	const double LineSecs = 0.06;

	// 一行一行寫出來。t 是這一頁出現多久了，整頁不超過 0.3 秒，剛好是規則開始收按鍵的時候
	void Write(string[] lines, double x, double y, int gap, Color color, double t, HorizontalAlignment align = Left)
	{
		for (var i = 0; i < lines.Length; i++)
		{
			var k = (t - 0.03 - i * LineSecs) / LineSecs;
			if (k <= 0)
				return;
			var s = T(lines[i]);
			var left = align == Center ? x - Wide(lines[i]) / 2 : x;
			_on.DrawString(Cubic, new Vector2(Px(left), Px(y + i * gap) + 5), k >= 1 ? s : s[..(int)(s.Length * k)], Left, -1, Size, color);
		}
	}

	// ---- 紙和框 ----

	// 一張紙：先鋪方格紙，再畫框，四個角不變形。small 是玩的時候用的，暗一點、單線框
	void Panel(double x, double y, double w, double h, bool small = false, double a = 1)
	{
		var at = new Rect2(Px(x), Px(y), Px(w), Px(h));
		var fade = new Color(1, 1, 1, (float)a);
		_on.DrawRect(new Rect2(at.Position + new Vector2(2, 3), at.Size), new Color(Black, (float)(0.45 * a)));
		var from = new Vector2((int)at.Position.X / 20 % 4, (int)at.Position.Y / 20 % 2) * 20; // 格線對齊左上角
		_on.DrawTextureRectRegion(Sheet("paper_plain"), at.Grow(-1), new Rect2(from, at.Size - new Vector2(2, 2)), small ? new Color(Tan, (float)a) : fade);
		Frame(at, small ? "panel" : "panel_paper", fade);
	}

	void Frame(Rect2 at, string id, Color tint) => RenderingServer.CanvasItemAddNinePatch(_on.GetCanvasItem(), at, Border, Sheet(id).GetRid(), Corner, Corner,
		RenderingServer.NinePatchAxisMode.Stretch, RenderingServer.NinePatchAxisMode.Stretch, false, tint);

	void Shade(double a) => _on.DrawRect(new Rect2(0, 0, W, H), new Color(Black, (float)a));

	// 整數像素的色塊
	void Bar(double x, double y, double w, double h, Color color) => _on.DrawRect(new Rect2((float)x, (float)y, (float)w, (float)h), color);

	public override void _Draw()
	{
		_on = this;
		if (Game == null)
		{
			DrawTitle();
			return;
		}
		DrawStatus();
		if (_view.Fade > 0)
			Shade(Math.Ceiling(Math.Min(1, _view.Fade) * 6) / 6);
		if (Game.Mode == Mode.Pause && (Tuning || Leaving)) // 暫停的框換成設定的紙，後面照樣是暗的
			Shade(0.6);
		if (Game.Valve?.State == ValveState.Hold && Game.Mode == Mode.Play)
			DrawHold();
	}

	// ---- 玩的時候 ----

	string _near = ""; // 現在寫著的提示，換一句就重新跳出來
	double _nearT;

	void DrawStatus()
	{
		var h = Game.Hero;
		for (var i = 0; i < h.MaxHp; i++)
			Put(this, "hud_cell", 14 + i * 12, 28, i >= h.Hp ? 1 : h.Hp == 1 && Math.Sin(_t * 9) > 0 ? 2 : 0);
		if (Game.Lost != null)
			DrawLostSlot(14 + h.MaxHp * 12);
		if (Game.Mode != Mode.Play)
			return;
		// 有寫按鍵的（有全形空格）就不用再加 ↑，要看中文原文。燈熄了以後什麼都不寫；轉場時、剛被送到別的地方的那幾格，Near 還是上一個地方的
		var near = Game.Day?.State == DayState.Dark || _view.Busy || Game.Fade > 0.6 ? "" : Game.Near;
		if (near != _near)
			(_near, _nearT) = (near, _t);
		if (near != "")
			Label((near.Contains('　') ? "" : T("{up} ")) + T(near), h.MidX - Game.CamX, h.Y - Game.CamY - 48 + Px(4 * Math.Max(0, 1 - (_t - _nearT) / 0.08)));
		if (Game.Msg != null)
			Label(Game.Msg.Text, W / 2, 58, Math.Min(1, Game.Msg.T * 2));
		if (Game.Day != null && Game.Nights.TryGetValue(Game.Day.N, out var night))
			DrawNight(night);
		if (Game.Boss is { State: not (BossState.Sleep or BossState.Dying) } boss)
		{
			var left = Px(256 * Math.Max(0, (double)boss.Hp / Game.BossHp));
			Panel(106, 243, 268, 16, true);
			Bar(111, 248, 258, 6, Ink);
			Bar(112, 249, left, 4, Rust);
			Bar(112, 249, left, 1, RustLit);
		}
		DrawCells(W - 12 - 10 * 8, 10, 8, 5, false);
		DrawName();
	}

	// 一亮一暗，最暗也有一半，貼在磚牆上才看得到
	float LostBlink => (float)(0.75 + 0.25 * Math.Sin(_t * 3));

	// 留在外面的那一格：只剩虛線的框
	void DrawLostSlot(double x)
	{
		var color = new Color(Amber, LostBlink);
		for (var i = 0; i < 3; i++)
		{
			Bar(x - 4 + i * 3, 13, 2, 1, color);
			Bar(x - 4 + i * 3, 26, 2, 1, color);
		}
		for (var i = 0; i < 4; i++)
		{
			Bar(x - 5, 14 + i * 3, 1, 2, color);
			Bar(x + 4, 14 + i * 3, 1, 2, color);
		}
	}

	void Label(string s, double x, double y, double a = 1)
	{
		var w = Wide(s) + 16;
		x = Math.Clamp(x, w / 2 + 6, W - w / 2 - 6);
		Panel(x - w / 2, y - 10, w, 20, true, a);
		Text(s, x, y, new Color(Ink, (float)a), Center);
	}

	// 夜班的長條：三台抽水機在哪裡、哪一台停了、你在哪裡、離天亮多久
	void DrawNight(Night night)
	{
		const int left = 190, w = 100;
		var first = World.Find("hall").X * World.CellW;
		var last = (World.Find("core").X + 1) * World.CellW;
		float At(double tx) => Px(left + Math.Clamp((tx - first) / (last - first), 0, 1) * w);
		Panel(left - 12, 6, w + 24, 31, true);
		Bar(left, 18, w, 1, InkSoft);
		var all = Game.Machines();
		for (var i = 0; i < all.Count; i++)
		{
			var stop = Game.Day.Stops[i];
			var x = At(all[i].Tx);
			var q = stop > 0 && Math.Sin(_t * 10) > 0 ? 4 : 3;
			Bar(x - q, 18 - q, q * 2 + 1, q * 2 + 1, stop > 0 ? Red : MachineOn);
			if (stop > 0)
				Bar(x - 7, 25, Px(14 * (1 - stop / Game.Patience)), 2, Red);
		}
		var me = At(Game.Hero.MidX / World.Tile);
		Bar(me - 2, 10, 5, 8, Ink);
		Bar(me - 1, 11, 3, 6, Amber);
		Bar(left, 29, w, 3, Ink);
		Bar(left, 29, Px(w * Math.Min(1, Game.Day.T / night.Long)), 3, Dawn);
	}

	// 拉著拉桿的時候：上面是阿讓唸的那一頁，鏽從畫面四邊慢慢長進來
	void DrawHold()
	{
		var v = Game.Valve;
		var lines = Story.Valve.Book[v.Page];
		var grow = 4 + v.Page * 16 + Math.Min(60, v.Time * (v.Page == 2 ? 4.5 : 1.7));
		for (var i = 0; i < 150; i++)
		{
			var n = RoomView.Noise(i, 71);
			var deep = grow * (0.35 + RoomView.Noise(i, 73) * 0.75) - 6;
			var along = (i / 4 + n) / 38;
			var (x, y) = (i % 4) switch
			{
				0 => (along * W, deep * 0.7 + 8),
				1 => (along * W, H - deep * 0.7 + 8),
				2 => (deep, along * H),
				_ => (W - deep, along * H),
			};
			Put(this, "lumps", x, y, (int)(n * 4));
		}
		Panel(86, 46, 308, 28 + lines.Length * 18);
		Write(lines, 106, 69, 18, Ink, v.Time);
	}

	// ---- 地名：走進另一段時，一筆刷出來，1 秒左右自己收 ----

	const double NameSecs = 1.25, NameBrush = 0.15;
	static readonly string[] Acts = ["第一段　水廠", "第二段　宿舍", "第三段　水脈", "第四段　死水段", "第五段　井底"];
	static readonly string[] Looks = ["plant", "dorm", "vein", "still", "deep"];
	Game _nameOf;
	string _look;
	double _nameT = NameSecs;
	int _nameY;

	void MoveName(double dt)
	{
		_nameT += dt;
		if (Game.Mode != Mode.Play || _view.Busy)
			return;
		var look = Game.Room.Look;
		if (_nameOf == Game && look == _look || !Game.Hero.Ground) // 從上面掉進來的，等落地再出來，才不會擋到人
			return;
		(_nameOf, _look) = (Game, look);
		if (Game.Flee == null && Game.Day == null) // 逃水和流十天有更要緊的事要看
			(_nameT, _nameY) = (0, Game.Hero.MidY - Game.CamY < 150 ? 190 : 96); // 人在上面就放下面
	}

	void DrawName()
	{
		if (_nameT >= NameSecs || _calm && _nameT < 0.05)
			return;
		const int wide = 340, high = 38, tip = 48; // tip：兩頭的毛邊
		var y = _nameY;
		var on = Px(wide * Math.Min(1, _nameT / NameBrush));
		var off = Px(wide * Math.Clamp((_nameT - NameSecs + NameBrush) / NameBrush, 0, 1));
		if (_calm)
			(on, off) = (wide, 0);
		// 長短一直變，兩頭都是毛的：只抽掉中間，毛邊跟著走
		var (from, to) = (Math.Min(off, wide - tip * 2), Math.Max(on, tip * 2));
		void Part(float x, float cut, float w) => Region(_on, "brush_name", W / 2 - wide / 2 + x, y - high / 2, new Rect2(cut, 0, w, high));
		Part(from, 0, tip);
		Part(from + tip, from + tip, to - from - tip * 2);
		Part(to - tip, wide - tip, tip);
		if (on == wide && off == 0)
			Text(Acts[Array.IndexOf(Looks, _look)], W / 2, y, Pale, Center, 2);
	}

	// ---- 跳出來的框：從中間一條張開，過頭一點再縮回來，字再一行一行出來 ----

	const double CloseSecs = 0.08;
	Spring _boxTop = new(5.5, 0.62), _boxBottom = new(5.5, 0.62);
	(Mode Mode, string[][] Pages, int Page)? _popup;
	double _popupT, _closeT = 1;
	bool _shaded, _dim; // _dim：從設定回來，後面本來就暗著，不用再慢慢暗

	void MovePopup(double dt)
	{
		if (Tuning) // 暫停的框直接不見，不要疊在滑上來的紙上面
		{
			(_popup, _closeT) = (null, 1);
			_box.Hide();
			return;
		}
		var open = !_view.Busy && (Game.Mode is Mode.Pause or Mode.Got || Game.Mode == Mode.Tell && Game.Scene is Scene.Card or Scene.Talk);
		_popupT += dt;
		_closeT += dt;
		if (open)
		{
			var now = (Game.Mode, Game.Pages, Game.Page);
			if (_popup == null)
				_boxTop.At = double.NaN; // 第一次畫的時候才知道要從哪裡張開
			if (_popup != now)
				(_popup, _popupT) = (now, 0);
			else if (_popupT > dt && Pressed())
				_popupT = 9; // 按一下，字全部出來
		}
		else if (_popup != null)
			(_popup, _closeT, _dim) = (null, 0, false);
		if (!open && _closeT > CloseSecs)
		{
			_box.Hide();
			return;
		}
		_step = dt;
		_box.Show();
		_box.QueueRedraw();
	}

	double _step;
	Rect2 _last; // 框最後畫在哪，收起來的時候用

	// 規則翻頁認的那幾個鍵
	public static bool Pressed() => Input.IsActionJustPressed("jump") || Input.IsActionJustPressed("attack") || Input.IsActionJustPressed("dash") || Input.IsActionJustPressed("up");

	void DrawPopup()
	{
		if (_popup == null)
		{
			var k = 1 - _closeT / CloseSecs;
			if (_shaded)
				Shade(0.6 * k);
			if (!_calm && _last.Size.Y * k > 14)
				Panel(_last.Position.X, _last.GetCenter().Y - _last.Size.Y * k / 2, _last.Size.X, _last.Size.Y * k);
			return;
		}
		_shaded = Game.Mode != Mode.Tell || Game.Scene == Scene.Card;
		if (_shaded)
			Shade(0.6 * Math.Min(1, (_dim || _popup?.Page > 0 ? 1 : _popupT) / 0.1));
		switch (Game.Mode)
		{
			case Mode.Pause:
				DrawPause();
				break;
			case Mode.Got:
				DrawGot();
				break;
			case Mode.Tell when Game.Scene == Scene.Card:
				DrawCard(Game.Pages[Game.Page]);
				break;
			case Mode.Tell: // 放上面，才不會擋到講話的人
				var lines = Game.Pages[Game.Page];
				var h = 32 + lines.Length * 18;
				Open(58, 36, 364, h);
				Write(lines, 76, 55, 18, Ink, _popupT);
				if (Settled)
					Text("{jump}", 408, 36 + h - 17, InkSoft, Right);
				break;
		}
	}

	bool Settled => _popupT > 0.2; // 框張開了，可以寫按鍵提示

	void Open(double x, double y, double w, double h)
	{
		if (double.IsNaN(_boxTop.At) || _calm)
		{
			var from = _calm ? h / 2 : 8;
			(_boxTop.At, _boxBottom.At, _boxTop.Speed, _boxBottom.Speed) = (y + h / 2 - from, y + h / 2 + from, 0, 0);
		}
		_boxTop.Step(y, _step);
		_boxBottom.Step(y + h, _step);
		_step = 0;
		var tall = _boxBottom.At - _boxTop.At;
		var wide = w * Math.Min(1, 0.7 + 0.3 * tall / h);
		_last = new Rect2(Px(x + (w - wide) / 2), Px(_boxTop.At), Px(wide), Px(tall));
		Panel(_last.Position.X, _last.Position.Y, _last.Size.X, _last.Size.Y);
	}

	void DrawCard(string[] lines)
	{
		var h = 52 + lines.Length * 18;
		var y = Px((H - h) / 2.0);
		Open(76, y, 328, h);
		if (_popupT > 0.05)
			Text("巡檢卡", 92, y + 16, RustInk);
		Bar(90, y + 26, Px(300 * Math.Min(1, _popupT / 0.15)), 1, Rust);
		Write(lines, 92, y + 40, 18, Ink, _popupT - 0.04);
		if (Settled)
			Text("{jump}", 390, y + h - 14, InkSoft, Right);
	}

	void DrawPause()
	{
		var h = Game.Hero;
		var sound = AudioServer.IsBusMute(0) ? "{mute} 開聲音" : "{mute} 靜音";
		DrawBox("暫停", [
			.. Flow("{left} {right} 移動", "{jump} 跳", "{attack} 攻擊", h.HasDash ? "{dash} 衝刺" : ""),
			.. Flow("{up} 使用", "{down} 從平台往下", "{map} 地圖", Settings.UsePad ? "" : sound),
			.. Flow(h.HasBoost ? "{up}+{dash} 往上噴" : "", h.HasShade ? "{cover} 遮燈" : "", Game.Taken.Contains("voice") ? "{voice} 放出燈裡的話" : ""),
			.. Flow(Settings.UsePad ? "" : "{fullscreen} 全螢幕", "{settings} 設定", "{pause} 繼續")]);
	}

	// 幾項接成一行，放不下就換行。空的不算
	static List<string> Flow(params string[] items)
	{
		List<string> lines = [];
		foreach (var item in items.Where(i => i != "").Select(T))
			if (lines.Count > 0 && lines[^1] + (Chinese ? "　" : "   ") + item is var longer && Wide(longer) <= 330)
				lines[^1] = longer;
			else
				lines.Add(item);
		return lines;
	}

	void DrawGot()
	{
		switch (Game.Got)
		{
			case 'D':
				DrawBox("蒸汽推進器", ["按 {dash} 往前衝，在空中也行。衝刺時不會受傷。", "撞得開鏽牆。背帶還是新的，後來沒有人來。", "{jump} 繼續"], "big_item_dash");
				break;
			case 'j':
				DrawBox("兩組推進器", ["阿沉背走的那組，早就沒電了。改接小提的電。", "按住 {up} 再按 {dash}，往上噴。落地才能再噴一次。", "{jump} 繼續"], "big_item_dash", 2);
				break;
			case 'C':
				DrawBox("遮光罩", ["按住 {cover} 把燈遮住，放開就亮。遮著走比較慢。", "追光的東西找不到你。罩子裡面刻著一個六。", "{jump} 繼續"], "big_item_shade");
				break;
			default:
				DrawBox("備用電瓶", ["電量上限多一格。那時候不缺電瓶，缺的是燈泡。", "{jump} 繼續"], "big_item_battery");
				break;
		}
	}

	// 最後一行是按鍵提示，寫淡一點。icon 可以畫一個或並排兩個
	void DrawBox(string title, string[] lines, string icon = null, int icons = 1)
	{
		var h = 58 + lines.Length * 18 + (icon == null ? 0 : 54);
		var y = Px((H - h) / 2.0);
		Open(66, y, 348, h);
		if (_popupT < 0.05)
			return;
		var line = Px(60 * Math.Min(1, (_popupT - 0.05) / 0.1));
		Bar(W / 2 - line, y + (icon == null ? 41 : 95), line * 2, 1, new Color(InkSoft, 0.6f));
		if (icon != null)
		{
			var hop = _calm ? 0 : -14 * Math.Exp(-_popupT * 9) * Math.Cos(_popupT * 22); // 東西掉到紙上，彈一下
			for (var i = 0; i < icons; i++)
				Put(_on, icon, W / 2 + (i * 2 - icons + 1) * 15, y + 62 + hop);
			y += 54;
		}
		Text(title, W / 2, y + 22, Ink, Center, 2);
		Write(lines[..^1], W / 2, y + 50, 18, Ink, _popupT - 0.05, Center);
		if (Settled)
			Text(lines[^1], W / 2, y + 50 + (lines.Length - 1) * 18, InkSoft, Center);
	}

	// ---- 標題 ----

	void DrawTitle()
	{
		DrawTexture(Sheet("title"), new Vector2(0, -1));
		DrawHalo(341, 59, 80 + Px(Math.Sin(_t * 2) * 2), Glow, 0.05f); // 頭盔上的探照燈
		DrawHalo(359, 171, 26); // 腰上的提燈
		Put(this, "big_hero", 332, 230, (int)(_t * 6));
		Put(this, "cat_sleep", 416, 229, (int)(_t * 6));
		Put(this, Chinese ? "logo" : "logo_en", 36, 102);
		Text("地下水廠停了三十年，", 40, 124, Ink);
		Text("井口的燈還亮著。", 40, 139, Ink);
		DrawKey(0, "{left} {right}", "移動");
		DrawKey(1, "{jump}", "跳，按久跳得高");
		DrawKey(2, "{attack}", "用扳手攻擊");
		DrawKey(3, "{up}", "使用");
		DrawKey(4, "{map}", "地圖");
		DrawKey(5, "{language}", Chinese ? "English" : "中文"); // 寫對方的語言，看不懂的人才找得到
		Panel(32, 238, 416, 22);
		if (Sure && HasSave)
		{
			const string again = "再按一次 {restart}", rest = "　丟掉舊進度重新開始　　{ui_accept}　繼續";
			var x = W / 2 - (Wide(again) + Wide(rest)) / 2;
			Text(again, x, 249, RustInk);
			Text(rest, x + Wide(again), 249, Ink);
		}
		else
			Text(HasSave ? "{ui_accept}　繼續上次的進度　　{restart}　重新開始　　{settings}　設定" : "{ui_accept}　開始　　{settings}　設定", W / 2, 249, Ink, Center);
	}

	void DrawKey(int i, string key, string use)
	{
		Text(key, 78, 157 + i * 14, RustInk);
		Text(use, Math.Max(124, 86 + Wide(key)), 157 + i * 14, Ink);
	}
}
