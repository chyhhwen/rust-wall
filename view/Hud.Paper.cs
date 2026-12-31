using System;
using System.Linq;
using Godot;
using static Godot.HorizontalAlignment;
using static Sprites;

// 整張的紙：過場、地圖、一段結束、設定。從下面滑進來，翻頁往左邊抽走，看完往下收。
public partial class Hud
{
	const double InSecs = 0.24, TurnSecs = 0.22, WriteSecs = 0.14, OutSecs = 0.15;
	static readonly Color ShaftRed = new("#7a3c22"), ShaftClear = new("#7fb0ba"), RippleRed = new("#99522f"), RippleClear = new("#aacfd2");
	static readonly Color Stain = new("#a4501f", 0.34f);

	enum Slide { None, In, Turn, Write, Out }

	Node2D _sheet, _gone; // 現在這張，和正要拿走的那張。拿走的不重畫，畫布會留著它最後的樣子
	(Mode Mode, string[][] Pages, int Page)? _leaf;
	Slide _slide;
	double _slideT, _pageT, _pictureT; // 這張紙動了多久；這一頁、這張圖出現多久
	string[] _oldLines;
	double _wait; // 新的字晚多久才開始寫。同一張紙上換字，要等舊的走掉
	bool _calm;

	public static bool IsPaper(Game g) => g.Mode is Mode.Map or Mode.End || g.Mode == Mode.Tell && g.Scene is not (Scene.Card or Scene.Talk);

	// 紙正往下收，規則先等一下，才不會還沒看到就被打
	public bool Leaving => _slide == Slide.Out;

	void TurnPages(double dt)
	{
		(Mode Mode, string[][] Pages, int Page)? leaf = Tuning ? (Mode.Pause, null, _keysPage ? 1 : 0) : Game != null && IsPaper(Game) && !_view.Acting ? (Game.Mode, Game.Pages, Game.Page) : null;
		_slideT += dt;
		_pageT += dt;
		_pictureT += dt;
		if (_pageT > dt && _leaf != null && Pressed())
			_pageT = 9; // 按一下，字全部出來
		if (leaf != _leaf)
		{
			if (_leaf == null)
				_slide = Slide.In;
			else if (leaf == null)
				_slide = Slide.Out;
			else
				_slide = SamePicture(_leaf.Value, leaf.Value) ? Slide.Write : Slide.Turn;
			if (_slide is Slide.Turn or Slide.Out)
				(_sheet, _gone) = (_gone, _sheet);
			_wait = _slide == Slide.Write ? 0.12 : 0.06;
			if (_slide == Slide.Write)
				_oldLines = _leaf.Value.Pages[_leaf.Value.Page];
			else
				_pictureT = 0;
			(_leaf, _slideT, _pageT) = (leaf, 0, 0);
			(_sheet.ZIndex, _gone.ZIndex) = (1, 2);
			if (_slide == Slide.Write)
				_gone.QueueRedraw();
		}
		var secs = _slide switch { Slide.In => InSecs, Slide.Turn => TurnSecs, Slide.Write => WriteSecs, _ => OutSecs };
		var k = Math.Min(1, _slideT / secs);
		if (_slide == Slide.Out && k > 0.2 && Pressed())
			k = 1;
		var come = _slide == Slide.In ? (1 - k) * (1 - k) * (1 - k) : 0; // 進來的先快後慢
		// 拿走的先往反方向動一點點，再越抽越快
		var go = _slide == Slide.None ? 1 : k * k * 1.1 - 0.1 * k;
		_sheet.Position = _calm ? Vector2.Zero : new Vector2(0, Px((H + 6) * come));
		_gone.Position = _calm ? Vector2.Zero : _slide == Slide.Out ? new Vector2(0, Px((H + 6) * go)) : new Vector2(-Px((W + 14) * go), 0);
		_sheet.Modulate = _calm ? new Color(1, 1, 1, (float)(1 - come)) : Colors.White;
		_gone.Modulate = _calm || _slide == Slide.Write ? new Color(1, 1, 1, (float)(1 - k)) : Colors.White;
		if (k >= 1)
			_slide = Slide.None;
		_sheet.Visible = _leaf != null;
		_gone.Visible = _slide is Slide.Turn or Slide.Write or Slide.Out;
		if (_leaf != null)
			_sheet.QueueRedraw();
	}

	// 只有字換了，圖還是同一張：紙不動，讓圖自己接著變
	bool SamePicture((Mode Mode, string[][] Pages, int Page) a, (Mode Mode, string[][] Pages, int Page) b) =>
		a.Mode == Mode.Tell && b.Mode == Mode.Tell && a.Pages == b.Pages && Picture(a.Page) == Picture(b.Page);

	int Picture(int page) => Game.Scene switch
	{
		Scene.Intro => page < Game.Pages.Length - 1 ? 0 : 1,
		Scene.Day => Math.Min(page, 1),
		Scene.Shut or Scene.Out => page,
		_ => 0,
	};

	void DrawSheet(Node2D node)
	{
		if (node == _gone)
		{
			if (_slide == Slide.Write)
				Write(_oldLines, Middle(_oldLines), 172, 20, Ink, 9, Center);
			return;
		}
		if (_leaf == null)
			return;
		if (!_calm)
			for (var i = 0; i < 4; i++) // 紙邊的影子
			{
				Bar(0, -2 - i * 2, W, 2, new Color(Black, 0.4f - i * 0.09f));
				Bar(W + i * 2, 0, 2, H, new Color(Black, 0.4f - i * 0.09f));
			}
		if (Tuning) // 從標題進來的話沒有 Game
		{
			if (_keysPage)
				DrawKeys();
			else
				DrawSettings();
			return;
		}
		switch (Game.Mode)
		{
			case Mode.Map:
				DrawMap();
				break;
			case Mode.End:
				DrawEnd();
				break;
			default:
				Paper();
				DrawPicture(Game.Page, (int)(_t * 6));
				Write(Game.Pages[Game.Page], Middle(Game.Pages[Game.Page]), 172, 20, Ink, _pageT - _wait, Center);
				if (_pageT > 0.3)
					Text("{jump}", W - 30, H - 18, InkSoft, Right); // 再右邊是紙上的鏽點
				break;
		}
	}

	// 字置中。第四行左邊是紙上的手寫字，英文長到會碰到的那一頁，整頁往右讓一點
	static double Middle(string[] lines) => W / 2 + (lines.Length < 4 ? 0 : Math.Max(0, Px(110 - W / 2 + Wide(lines[3]) / 2)));

	// 整張的紙。plain 是沒有草圖的，上面要寫很多字的時候用
	void Paper(bool plain = false)
	{
		_on.DrawTexture(Sheet(plain ? "paper_plain" : "paper"), new Vector2(0, -1));
		if (plain)
			Frame(new Rect2(1, 1, W - 2, H - 2), "panel_paper", Colors.White);
	}

	// ---- 過場的圖。都會動：t 從這張圖出現算起 ----

	// 從 from 秒開始，花 secs 秒從 0 到 1，先慢後快再慢
	static double Ease(double t, double from, double secs) => Mathf.SmoothStep(0, 1, Math.Clamp((t - from) / secs, 0, 1));

	// 燈後面一圈一圈的光
	void DrawHalo(double x, double y, double r) => DrawHalo(x, y, r, Halo, 0.1f);

	void DrawHalo(double x, double y, double r, Color tone, float a)
	{
		for (var i = 0; i < 4; i++)
			_on.DrawCircle(new Vector2((float)x, (float)y), Px(r * (1 - i * 0.22)), new Color(tone, a));
	}

	void DrawPicture(int page, int frame)
	{
		const int mid = W / 2;
		var t = _pictureT;
		switch (Game.Scene)
		{
			case Scene.Intro when page < Game.Pages.Length - 1: // 燈慢慢亮起來
				DrawHalo(mid, 84, 96 * Ease(t, 0.45, 0.9));
				if (t < 0.5)
					Put(_on, "big_lamp_out", mid, 0);
				else
					Put(_on, "big_lamp", mid, 0, frame);
				break;
			case Scene.Intro: // 整個人有 179 高，這裡只露出膝蓋以上，從線下面站上來
				var up = Px(60 * (1 - Ease(t, 0.12, 0.45)));
				DrawHalo(mid + 8, 20 + up, 96);
				_on.DrawTextureRectRegion(Sheet("big_hero"), new Rect2(mid - 64, 9 + up, 128, 143 - up), new Rect2(frame % 8 * 130, 0, 128, 143 - up));
				Bar(mid - 110, 152, 220, 2, Ink);
				break;
			case Scene.Descent: // 走廊上替七號留的那盞燈
				DrawHalo(mid, 98, 96 * Ease(t, 0.2, 0.9) + Px(Math.Sin(_t * 2) * 2));
				Put(_on, "big_lamp7", mid, 0);
				Text("七", mid, 148, RustInk, Center);
				break;
			case Scene.Spill: // 掛在牆上的工作紀錄，一格停一格鏽
				Put(_on, "big_log", mid, 142);
				break;
			case Scene.Rise:
				DrawRise(mid, page, frame);
				break;
			case Scene.Day:
				DrawDay(mid, page);
				break;
			case Scene.Shut:
				DrawShut(mid, page, frame);
				break;
			case Scene.Out:
				DrawOut(mid, page, frame);
				break;
			default:
				DrawFall(mid, page);
				break;
		}
	}

	// 總閥打開：水從上面沖下來。第二頁紅水追下來蓋過去，把紙也染紅
	void DrawFall(int mid, int page)
	{
		const int top = 24 - 32, foot = 152;
		const int ragged = 22; // 水頭不整齊，每一條差這麼多
		var clear = Px((foot - top + ragged) * Math.Clamp((_pictureT - 0.2) * 2.4, 0, 1));
		var red = page == 0 ? 0 : page > 1 ? foot - top + ragged : Px((foot - top + ragged) * Math.Min(1, _pageT * 1.8));
		var wet = page == 0 ? 0 : page > 1 ? 1 : Ease(_pageT, 0.3, 1.5);
		for (var i = 0; i < 48 && wet > 0; i++) // 一條一條往兩邊滲出去，長短不一
			foreach (var side in new[] { -1, 1 })
			{
				var far = Px((20 + RoomView.Noise(i, side + 5) * 34 + RoomView.Noise(i / 5, side + 9) * 60) * wet * (0.4 + i / 80.0));
				Bar(side < 0 ? mid - 90 - far : mid + 90, 8 + i * 3, far, 3, Stain);
			}
		for (var i = 0; i < 7; i++) // 疊在一起，看起來是一整片
		{
			var lag = Px(RoomView.Noise(i, 31) * ragged);
			for (var k = 0; k < 5; k++)
			{
				var y = top + k * 32;
				var f = (int)(_t * 12) + i * 3;
				Pour("fall_clean", mid - 78 + i * 26, y, clear - lag - k * 32, f, i % 2 == 1);
				Pour("fall", mid - 78 + i * 26, y, red - lag - k * 32, f, i % 2 == 1);
			}
		}
		Bar(mid - 100, foot, 200, 2, Ink);
	}

	// 一節水，只畫上面 long 像素
	void Pour(string id, double x, double y, double wide, int frame, bool flip)
	{
		var h = (float)Math.Clamp(wide, 0, 32);
		if (h <= 0)
			return;
		_on.DrawSetTransform(new Vector2((float)x, (float)y), 0, new Vector2(flip ? -1 : 1, 1));
		_on.DrawTextureRectRegion(Sheet(id), new Rect2(-17, 0, 34, h), new Rect2(frame % 8 * 36, 0, 34, h));
		_on.DrawSetTransform(Vector2.Zero);
	}

	// 井筒底下，水往上漲，把人往上推
	void DrawRise(int mid, int page, int frame)
	{
		var red = page == 0 ? 0 : Ease(_pageT, 0.1, 0.7);
		var level = 136 - 40 * Ease(_pictureT, 0.15, 1.8) - 26 * (page == 0 ? 0 : Ease(_pageT, 0, 1.6));
		var top = Px(level + Math.Sin(_t * 2.6) * 1.5);
		Put(_on, "big_shaft", mid, 148);
		var tone = ShaftClear.Lerp(ShaftRed, (float)red);
		for (var i = 0; i < 7; i++)
		{
			var x = mid - 48 + i * 16;
			Bar(x - 8, top + 10, 16, 138 - top, tone);
			Put(_on, red > 0.5 ? "water_rust" : "water_clean", x, top + 16, frame);
		}
		for (var i = 0; i < 16; i++) // 水裡的波紋
		{
			var y = top + 18 + (int)(RoomView.Noise(i, 3) * (122 - top));
			Bar(mid - 54 + Px(RoomView.Noise(i, 5) * 88 + Math.Sin(_t * 1.5 + i) * 3), y, 8 + (int)(RoomView.Noise(i, 7) * 12), 1, red > 0.5 ? RippleRed : RippleClear);
		}
		var feet = Math.Min(top - 14, 90) + Px(Math.Sin(_t * 2.6 - 0.8) * 2);
		Put(_on, "hero_pack", mid - 16, feet);
		Put(_on, "hero_air", mid - 16, feet, frame % 4);
	}

	// 換日子的畫面：一瓶水，一天比一天清，先看到上一次的，再一層一層換過來。第十天後面是那張報失單
	void DrawDay(int mid, int page)
	{
		if (Game.Day.N != 10 || page == 0)
		{
			DrawHalo(mid, 92, 90);
			var id = $"big_bottle_{Game.Day.N}";
			Put(_on, id, mid, 142);
			if (Game.Day.N > 1)
			{
				var left = Px(104 * (1 - Ease(_pictureT, 0.5, 1.6))); // 從上面開始變清
				Region(_on, Game.Day.N == 7 ? "big_bottle_1" : "big_bottle_7", mid - 30, 144 - left, new Rect2(0, 104 - left, 60, left));
			}
			Bar(mid - 110, 141, 220, 3, Ink);
			Bar(mid - 109, 142, 218, 1, Shelf);
			return;
		}
		Put(_on, "big_paper", mid, 142);
		Text("報失單", mid, 50, Ink, Center);
		Text("短少：", mid, 80, Ink, Center);
		Text("六號燈一盞。", mid, 95, Ink, Center);
		if (page == 1)
			return;
		var line = Wide("六號燈一盞。") + 12;
		Bar(mid - Px(line / 2), 98, Px(line * Ease(_pageT, 0.35, 0.35)), 1, Red); // 劃掉，再寫上名字
		if (_pageT > 0.8)
			Write(["阿沉，一人。"], mid, 118, 0, InkBlue, (_pageT - 0.8) / 6, Center);
	}

	// 兩個結局的圖
	void DrawShut(int mid, int page, int frame)
	{
		switch (page)
		{
			case 0:
				Put(_on, "big_valve", mid, 84);
				break;
			case 1:
				Put(_on, "big_paper", mid, 142);
				Text("告示", mid, 50, Ink, Center);
				Text("機器故障。", mid, 92, RustInk, Center);
				break;
			case 2: // 井口的鉤子，燈還亮著
				DrawHalo(mid, 84, 96);
				Put(_on, "big_lamp", mid, 0, frame);
				break;
			case 3:
				Put(_on, "big_tap", mid, 140);
				var k = _t * 0.7 % 1;
				for (var r = 0; r < 2; r++)
					_on.DrawArc(new Vector2(mid, 78), 14 + Px(k * 30) + r * 6, 0, Mathf.Tau, 40, new Color(RustInk, (float)(1 - k)), 1);
				break;
		}
	}

	void DrawOut(int mid, int page, int frame)
	{
		switch (page)
		{
			case 0:
				Put(_on, "big_lamp_out", mid, 0);
				break;
			case 1: // 他走過來，站在燈前面
				Put(_on, "big_lamp_out", mid + 44, 0);
				Put(_on, "big_youth", mid - 60 - 46 * (1 - Ease(_pictureT, 0.2, 0.8)), 144, frame);
				break;
			case 2: // 沿著井壁的鐵梯一階一階走下去，貓跟在後面
				Put(_on, "big_stairs", mid, 148);
				var x = Math.Min(172, 74 + _pictureT * 20);
				DrawHalo(mid - 108 + x, Step(x) - 16, 60);
				Put(_on, "cat_sit", mid - 172 + x, Step(x - 52), frame, true);
				Put(_on, "youth_lamp", mid - 120 + x, Step(x), frame);
				break;
		}

		static double Step(double x) => 60 + Math.Floor((x - 20) / 25) * 11;
	}

	void DrawEnd()
	{
		Paper(true);
		var shut = Game.Ending == Ending.Shut;
		Text(Game.Act < 6 ? Acts[Game.Act - 1] : shut ? "關上" : "撐過去", W / 2, 90, Ink, Center, 2);
		var line = Px(90 * Ease(_pageT, 0.12, 0.2));
		Bar(W / 2 - line, 112, line * 2, 1, InkSoft);
		DrawScore(0, "時間", $"{(int)(Game.Time / 60)}:{(int)Game.Time % 60:00}");
		DrawScore(1, "地圖", $"{Game.Seen.Count} / {CellCount}");
		DrawScore(2, "備用電瓶", Found('H'));
		DrawScore(3, "巡檢卡", Found('N'));
		DrawScore(4, "倒下", Fill("%d 次", Game.Deaths));
		if (_pageT > 0.7) // 規則這時候才收按鍵
			Text(Game.Act == 5 ? "{jump}　繼續往上" : Game.Act < 6 ? "{jump}　繼續往下" : shut ? "{jump}　回到關上總閥之前" : "《鏽井》到這裡結束。{jump} 可以繼續逛。", W / 2, 214, RustInk, Center);
	}

	// 一欄一欄蓋上去
	void DrawScore(int i, string name, string value)
	{
		var t = _pageT - 0.2 - i * 0.07;
		if (t < 0)
			return;
		var drop = _calm ? 0 : -Px(6 * Math.Max(0, 1 - t / 0.07));
		Text(name, 60 + i * 90, 146, InkSoft, Center);
		Text(value, 60 + i * 90, 164 + drop, Ink, Center);
	}

	string Found(char ch) => $"{Game.World.Markers.Count(m => m.Ch == ch && Game.Taken.Contains(m.Id))} / {Game.World.Markers.Count(m => m.Ch == ch)}";
}
