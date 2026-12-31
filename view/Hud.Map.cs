using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using static Godot.HorizontalAlignment;
using static Sprites;

// 地圖：右上角的小張和按地圖鍵的整張
public partial class Hud
{
	static readonly Dictionary<string, Color> MapColors = new()
	{
		["plant"] = new("#93a8a2"), ["dorm"] = new("#c59d77"), ["vein"] = new("#8799ab"), ["still"] = new("#b9aa6e"), ["deep"] = new("#c3cdb9"),
	};
	// 六種記號：形狀都不一樣，轉成灰階也分得出來。K 是黑框
	static readonly Dictionary<char, Color> MarkTones = new()
	{
		['K'] = new("#3a2115"), ['R'] = new("#d0432a"), ['W'] = new("#fbf3db"), ['Y'] = new("#efb544"), ['B'] = new("#7a3a1c"), ['b'] = new("#d08c5a"),
		['G'] = new("#86a85a"), ['g'] = new("#c3d79a"), ['C'] = new("#c68c3e"), ['L'] = new("#fff3c4"),
	};
	static readonly string[] HereMark = [".KKKKKKK.", "KRRRRRRRK", "KRRWWWRRK", "KRRWWWRRK", "KRRRRRRRK", ".KRRRRRK.", "..KRRRK..", "...KRK...", "....K...."];
	static readonly string[] StationMark = ["....KKKK", "...KYYK.", "..KYYK..", ".KYYKKK.", "KYYYYYK.", ".KKKYYK.", "..KYYK..", ".KYYK...", ".KKK...."];
	static readonly string[] RustMark = ["KKKKKKK", "KBBbBBK", "KBbBBBK", "KBBbBBK", "KBBBbBK", "KBBbBBK", "KBbBBBK", "KKKKKKK"];
	static readonly string[] ItemMark = ["...K...", "..KgK..", ".KgGGK.", "KgGWGGK", ".KGGGK.", "..KGK..", "...K..."];
	static readonly string[] LostMark = ["..KKK..", "KKKCKKK", "KCCCCCK", "KCLLLCK", "KCLLLCK", "KCLLLCK", "KCCCCCK", "KKKKKKK"];
	static readonly string[] DoorMark = ["KKKWWWWKKK", "KKKWWWWKKK"];
	static readonly (int X, int Y)[] Sides = [(-1, 0), (1, 0), (0, -1), (0, 1)];
	static readonly int CellCount = World.Rooms.Sum(r => r.W * r.H);

	readonly FontVariation _tight = new() { BaseFont = Cubic, SpacingGlyph = -1 }; // 中文的房間名字要擠一點；英文擠了會黏在一起
	// 牆和充電站的位置不會變，算一次就好
	readonly Dictionary<(int X, int Y, int Dx, int Dy), bool> _open = [];
	HashSet<Room> _stations;

	void DrawCells(int left, int top, int w, int h, bool big)
	{
		var hereX = (int)Math.Floor(Game.Hero.MidX / World.Tile / World.CellW);
		var hereY = (int)Math.Floor(Game.Hero.MidY / World.Tile / World.CellH);
		(int, int)? lost = Game.Lost is { } l ? ((int)((l.X + 5) / World.Tile / World.CellW), (int)(l.Y / World.Tile / World.CellH)) : null;
		_stations ??= [.. Game.World.Markers.Where(m => m.Ch == 'S').Select(m => m.Room)];
		foreach (var r in World.Rooms)
		{
			var color = MapColors[r.Look];
			if (!big) // 右上角的小地圖貼在暗的畫面上，顏色壓深
				color = color.Darkened(0.45f);
			var fill = _stations.Contains(r) ? color.Lightened(0.45f) : color;
			for (var y = r.Y; y < r.Y + r.H; y++)
				for (var x = r.X; x < r.X + r.W; x++)
				{
					if (!Game.Seen.Contains((x, y)))
						continue;
					var at = new Rect2(left + x * w, top + y * h, w, h);
					_on.DrawRect(at, !big && x == hereX && y == hereY ? Glow : fill);
					if (!big && (x, y) == lost) // 留在外面的那一格電，跟左上角的虛線一起閃
						_on.DrawRect(at, new Color(Amber, LostBlink));
					foreach (var (dx, dy) in Sides)
						if (x + dx < r.X || x + dx >= r.X + r.W || y + dy < r.Y || y + dy >= r.Y + r.H)
							DrawSide(at, dx, dy, big ? Ink : Soft, IsOpen(x, y, dx, dy), big ? Pale : color);
				}
		}
	}

	// 房間的一條邊，有開口的留一段缺口
	void DrawSide(Rect2 at, int dx, int dy, Color wall, bool open, Color gap)
	{
		var x = at.Position.X + (dx > 0 ? at.Size.X - 1 : 0);
		var y = at.Position.Y + (dy > 0 ? at.Size.Y - 1 : 0);
		var third = (dx != 0 ? at.Size.Y : at.Size.X) / 3;
		Bar(x, y, dx != 0 ? 1 : at.Size.X, dx != 0 ? at.Size.Y : 1, wall);
		if (!open)
			return;
		if (dx != 0)
			Bar(x, Px(y + third), 1, Math.Ceiling(third), gap);
		else
			Bar(Px(x + third), y, Math.Ceiling(third), 1, gap);
	}

	bool IsOpen(int x, int y, int dx, int dy)
	{
		if (!_open.TryGetValue((x, y, dx, dy), out var open))
			_open[(x, y, dx, dy)] = open = FindOpen(x, y, dx, dy);
		return open;
	}

	bool FindOpen(int x, int y, int dx, int dy)
	{
		if (y + dy < 0)
			return false;
		for (var i = 0; i < (dx != 0 ? World.CellH : World.CellW); i++)
		{
			var tx = x * World.CellW + (dx == 0 ? i : dx > 0 ? World.CellW - 1 : 0);
			var ty = y * World.CellH + (dy == 0 ? i : dy > 0 ? World.CellH - 1 : 0);
			if (Game.World.At(tx, ty) != '#')
				return true;
		}
		return false;
	}

	const int CellW = 46, CellH = 26; // 整張地圖上，一個畫面多大
	const int MapX = (W - 10 * CellW) / 2, MapY = 44;

	record struct Mark(string[] Shape, double X, double Y);

	readonly Dictionary<Room, List<Mark>> _marks = [];
	Vector2 _here; // 圖釘的尖端

	void DrawMap()
	{
		const int right = MapX + 10 * CellW;
		Paper(true);
		Text("地圖", MapX, 25, Ink, Left, 2);
		Text(Fill("走過 %d / %d 格", Game.Seen.Count, CellCount), right, 27, InkSoft, Right);
		DrawCells(MapX, MapY, CellW, CellH, true);
		foreach (var list in _marks.Values)
			list.Clear();
		AddMarks();
		_here = OnMap(Game.Hero.MidX / World.Tile, Game.Hero.MidY / World.Tile);
		foreach (var r in World.Rooms)
			DrawRoom(r);
		DrawMark(HereMark, _here.X, _here.Y - 4 - (_calm || Math.Sin(_t * 5) > 0 ? 0 : 1)); // 圖釘，尖端指著人
		double x = Legend(HereMark, "你在這裡", MapX, 236);
		x = Legend(StationMark, "充電站", x, 236);
		if (Game.Lost != null)
			Legend(LostMark, "留下的電", x, 236);
		x = Legend(ItemMark, "還沒找到的東西", MapX, 250);
		x = Legend(RustMark, "鏽牆", x, 250);
		Legend(DoorMark, "門口", x, 250);
		Text("{map} 關閉", right, 250, InkSoft, Right);
	}

	// 記號、空 3、字、空 14。回傳下一項從哪裡開始
	double Legend(string[] shape, string name, double x, double y)
	{
		var wide = shape[0].Length;
		DrawMark(shape, x + wide / 2, y);
		Text(name, x + wide + 3, y, InkSoft);
		return x + wide + 3 + Wide(name) + 14;
	}

	void AddMarks()
	{
		var world = Game.World;
		foreach (var m in world.Markers)
			if (SeenAt(m.Tx, m.Ty))
				if (m.Ch == 'S')
					AddMark(StationMark, m.Tx, m.Ty);
				else if (m.Ch is 'D' or 'H' or 'N' or 'C' && !Game.Taken.Contains(m.Id))
					AddMark(ItemMark, m.Tx, m.Ty);
		if (Game.Lost is { } lost)
			AddMark(LostMark, (int)((lost.X + 5) / World.Tile), (int)(lost.Y / World.Tile));
		// 鏽牆是一整片格子，連在一起的只畫一個，放在中間
		var done = new HashSet<(int, int)>();
		for (var ty = 0; ty < world.Lines; ty++)
			for (var tx = 0; tx < world.Cols; tx++)
				if (world.Grid[ty, tx] == 'X' && SeenAt(tx, ty) && !done.Contains((tx, ty)))
				{
					var all = world.RustCluster(tx, ty);
					done.UnionWith(all);
					AddMark(RustMark, all.Average(c => c.X), all.Average(c => c.Y));
				}
	}

	void AddMark(string[] shape, double tx, double ty)
	{
		var r = World.RoomAt(tx * World.Tile, ty * World.Tile);
		if (r == null)
			return;
		if (!_marks.TryGetValue(r, out var list))
			_marks[r] = list = [];
		var at = OnMap(tx, ty);
		list.Add(new Mark(shape, at.X, at.Y));
	}

	static Vector2 OnMap(double tx, double ty) => new(Px(MapX + tx / World.CellW * CellW), Px(MapY + ty / World.CellH * CellH));

	bool SeenAt(int tx, int ty) => Game.Seen.Contains((tx / World.CellW, ty / World.CellH));

	// 一間房的名字和記號。只寫走過的，名字放在走過的那一段中間；放不下的中文名字折成兩行，記號改放右半邊
	void DrawRoom(Room r)
	{
		int first = -1, last = -1;
		for (var x = r.X; x < r.X + r.W; x++)
			for (var y = r.Y; y < r.Y + r.H; y++)
				if (Game.Seen.Contains((x, y)))
				{
					first = first < 0 ? x : first;
					last = x;
				}
		if (first < 0)
			return;
		var left = MapX + first * CellW;
		var wide = (last - first + 1) * CellW;
		var top = MapY + r.Y * CellH;
		var font = Chinese ? _tight : Cubic;
		var name = T(r.Name);
		var list = _marks.GetValueOrDefault(r);
		if (Chinese && name.Length == 4 && Wide(name, 1, font) > wide - 4)
		{
			DrawRoomName(r, name[..2], left + 2, top + 6, Left, font);
			DrawRoomName(r, name[2..], left + 2, top + 17, Left, font);
			var here = r == Game.Room;
			if (here) // 左半邊是字，圖釘站中間，記號再往右讓一點
				_here = new Vector2(left + 31, Math.Clamp(_here.Y, top + 11, top + 23));
			if (list == null)
				return;
			list.Sort((a, b) => (a.Shape == StationMark ? 0 : 1) - (b.Shape == StationMark ? 0 : 1));
			for (var i = 0; i < list.Count; i++)
				DrawMark(list[i].Shape, left + (here ? 41 : 36), top + (list.Count == 1 ? 13 : 8 + i * 10));
			return;
		}
		if (r == Game.Room) // 站在高處也不要蓋到名字
			_here.Y = Math.Max(_here.Y, top + 22);
		if (Wide(name, 1, font) <= wide)
			DrawRoomName(r, name, left + wide / 2.0, top + 8, Center, font);
		else if (last < r.X + r.W - 1) // 只走過一部分，名字比那一段寬：往還沒走過的那邊伸，不要壓到隔壁房間
			DrawRoomName(r, name, left + 3, top + 8, Left, font);
		else
			DrawRoomName(r, name, left + wide - 2, top + 8, Right, font);
		if (list == null)
			return;
		// 由左往右，離左邊那個至少 9 像素；擠出右邊的再一個一個往左推回來
		list.Sort((a, b) => a.X.CompareTo(b.X));
		var side = MapX + r.X * CellW + 5.0;
		for (var i = 0; i < list.Count; i++)
		{
			list[i] = list[i] with { X = Math.Max(list[i].X, side) };
			side = list[i].X + 9;
		}
		side = MapX + (r.X + r.W) * CellW - 6;
		for (var i = list.Count - 1; i >= 0; i--)
		{
			var x = Math.Min(list[i].X, side);
			DrawMark(list[i].Shape, x, Math.Clamp(list[i].Y, top + 20, MapY + (r.Y + r.H) * CellH - 6));
			side = x - 9;
		}
	}

	void DrawRoomName(Room r, string name, double x, double y, HorizontalAlignment align, Font font)
	{
		var edge = MapColors[r.Look].Lightened(0.45f);
		foreach (var (dx, dy) in Sides)
			Text(name, x + dx, y + dy, edge, align, 1, font);
		Text(name, x, y, Ink, align, 1, font);
	}

	// 照字畫像素，(x, y) 是正中間。同色的連成一段，少畫幾次
	void DrawMark(string[] shape, double x, double y)
	{
		var left = Px(x) - shape[0].Length / 2;
		var top = Px(y) - shape.Length / 2;
		for (var j = 0; j < shape.Length; j++)
			for (var i = 0; i < shape[j].Length;)
			{
				var from = i;
				while (++i < shape[j].Length && shape[j][i] == shape[j][from])
				{
				}
				if (shape[j][from] != '.')
					Bar(left + from, top + j, i - from, 1, MarkTones[shape[j][from]]);
			}
	}
}
