using System;
using Godot;
using static Sprites;

// 轉場。換房間：刷子從走過去的那一邊刷黑，再往同一邊掀開。倒下：收成腰上的燈，重生再從腰上的燈打開。
// 要留住「上一個畫面」不用拍下來：畫布會留著上一次畫的東西，這段時間不重畫就是了。
public partial class RoomView
{
	const double CoverSecs = 0.13, FullSecs = 0.04, WipeSecs = 0.3, IrisSecs = 0.3;
	const int Bristle = 64, Solid = 24, Lap = 20; // 刷痕邊的寬、裡面全實的寬、跟實心方塊疊多少
	static readonly Color Brushed = new("#1a2426");

	enum Veil { None, Wipe, Iris }

	Veil _veil;
	double _veilT;
	int _veilWay = 1;
	bool _entered; // 這次轉場已經換到新房間了
	bool _muted; // 規則換房間時會黑一下（Fade），轉場已經蓋過了就不再黑一次
	bool _wasPaper, _wasDead;
	Game _game; // 畫面上現在是哪一局、哪一間
	Room _room;
	Node2D _top; // 蓋在介面上面

	// 正在轉場或使力，規則先停住。規則一換房間，還沒畫就已經是 true
	public bool Busy => Game != null && (_veil != Veil.None || Acting || _hud.Leaving || _wasDead && Game.Mode != Mode.Dead || !Hud.IsPaper(Game) && (Game != _game || Game.Room != _room));

	// 還在蓋上去，畫面和介面都停在上一個樣子
	public bool Held => _veil == Veil.Wipe && !_entered;

	public double Fade => _muted ? 0 : Game.Fade;

	// 往前走一格。回傳 true 是這一格不要重畫
	bool StepVeil(double dt)
	{
		if (Game.Fade <= 0)
			_muted = false;
		if (Hud.IsPaper(Game) && !Acting) // 整張紙蓋著，後面不用畫
		{
			_veil = Veil.None;
			_wasPaper = true;
			return true;
		}
		if (_veil != Veil.None)
		{
			_veilT += dt;
			if (!_entered && _veilT >= CoverSecs)
				Enter();
			if (_veilT >= (_veil == Veil.Wipe ? WipeSecs : IrisSecs))
				_veil = Veil.None;
		}
		if (_wasDead && Game.Mode != Mode.Dead)
		{
			Enter();
			Raise(Veil.Iris);
		}
		else if (_veil == Veil.None && (Game != _game || Game.Room != _room))
		{
			if (_wasPaper)
				Enter();
			else
				Raise(Veil.Wipe);
		}
		_wasPaper = false;
		_wasDead = Game.Mode == Mode.Dead;
		return Held;
	}

	void Raise(Veil veil)
	{
		var h = Game.Hero;
		(_veil, _veilT, _entered) = (veil, 0, veil == Veil.Iris);
		_veilWay = h.Vx != 0 ? Math.Sign(h.Vx) : h.Face;
	}

	void Enter()
	{
		if (Game != _game)
			_glow = LampSize();
		(_game, _room, _entered, _muted) = (Game, Game.Room, true, true);
		_flood = 0;
		Settle();
		_camX.At = _calm ? 0 : -8 * _veilWay; // 新的房間也是被推進來的
		_camX.Speed = 0;
	}

	// 腰上的燈，畫面上的位置
	Vector2 HipLamp() => _foot + new Vector2(-9 * _face, -5) - Cam();

	void DrawVeil()
	{
		if (Game == null)
			return;
		if (_veil == Veil.None && !Hud.IsPaper(Game))
			DrawVoice();
		if (Game.Mode == Mode.Dead)
			DrawDying();
		else if (_veil != Veil.None && _calm)
		{
			var secs = _veil == Veil.Wipe ? WipeSecs : IrisSecs;
			var a = _entered ? (secs - _veilT) / (secs - CoverSecs) : _veilT / CoverSecs;
			Black(Math.Clamp(a, 0, 1));
		}
		else if (_veil == Veil.Iris)
			DrawIris(HipLamp(), Math.Pow(_veilT / IrisSecs, 2) * 560);
		else if (_veil == Veil.Wipe)
			DrawWipe();
	}

	void Black(double a) => _top.DrawRect(new Rect2(0, 0, W, H), new Color(Brushed, (float)a));

	// 黑的一直往同一邊走：前面那一邊是刷毛，蓋滿以後，後面那一邊也是刷毛
	void DrawWipe()
	{
		var cover = Math.Min(1, _veilT / CoverSecs);
		var open = Math.Clamp((_veilT - CoverSecs - FullSecs) / (WipeSecs - CoverSecs - FullSecs), 0, 1);
		var left = -_veilWay; // 黑往哪邊走
		// 用「往左走」來算，往右走就整個對稱過去
		int front = (int)Px(W + Bristle - (W + Bristle - Solid + 4) * cover * cover), back = (int)Px(W - Solid + 4 - (W + Bristle) * (1 - Math.Pow(1 - open, 2)));
		if (open == 0)
		{
			Edge(front, true);
			Fill(front - Lap, W);
		}
		else
		{
			Fill(0, back + Lap);
			Edge(back, false);
		}

		void Edge(int x, bool bristlesLeft) => Put(_top, "wipe", left < 0 ? x : W - x, H, 0, bristlesLeft == left < 0);

		void Fill(int x0, int x1)
		{
			x0 = Math.Max(x0, 0);
			x1 = Math.Min(x1, W);
			if (x1 > x0)
				_top.DrawRect(new Rect2(left < 0 ? x0 : W - x1, 0, x1 - x0, H), Brushed);
		}
	}

	// 倒下的 1.3 秒：收成腰上的燈，停一下，熄掉
	void DrawDying()
	{
		var t = Game.ModeT;
		var lamp = HipLamp();
		if (_calm)
			Black(Math.Min(1, t * 2.5));
		else
		{
			var k = Math.Clamp((t - 0.12) / 0.4, 0, 1);
			DrawIris(lamp, t < 0.75 ? Mathf.Lerp(560, 20, 1 - Math.Pow(1 - k, 3)) + (k == 1 ? Px(Math.Sin(_t * 30)) : 0) : 20 * (1 - (t - 0.75) / 0.12));
		}
		if (t > 0.5)
			Hud.Text(_top, "沒電了", W / 2, !_calm && Math.Abs(lamp.Y - H / 2) < 46 ? lamp.Y + (lamp.Y > H / 2 ? -46 : 46) : H / 2, Pale, HorizontalAlignment.Center, 2);
	}

	static readonly Color Pale = new("#fbf3db");

	// 圓的外面全黑，一排一排畫，邊才是整格的像素。邊上留一圈燈的顏色。寬度一樣的排合起來畫一次
	void DrawIris(Vector2 at, double r)
	{
		if (r <= 0)
		{
			Black(1);
			return;
		}
		int Half(double radius, int y)
		{
			var dy = Math.Abs(y + 0.5 - at.Y);
			return dy < radius ? (int)Px(Math.Sqrt(radius * radius - dy * dy)) : -1;
		}
		var rim = r < 200 ? 2 : 0;
		var from = 0;
		for (var y = 1; y <= H; y++)
		{
			var (hole, ring) = (Half(r, from), Half(r + rim, from));
			if (y < H && Half(r, y) == hole && Half(r + rim, y) == ring)
				continue;
			Row(at.X - W * 2, at.X - Math.Max(ring, 0), Brushed);
			Row(at.X + Math.Max(ring, 0), at.X + W * 2, Brushed);
			if (ring > hole && ring > 0)
			{
				Row(at.X - ring, at.X - Math.Max(hole, 0), Glow);
				Row(at.X + Math.Max(hole, 0), at.X + ring, Glow);
			}
			from = y;

			void Row(float x0, float x1, Color color)
			{
				(x0, x1) = (Math.Max(x0, 0), Math.Min(x1, W));
				if (x1 > x0)
					_top.DrawRect(new Rect2(x0, from, x1 - x0, y - from), color);
			}
		}
	}
}
