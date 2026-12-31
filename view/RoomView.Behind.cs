using System;
using Godot;
using static Sprites;

// 背景、站在角色後面的東西、牆
public partial class RoomView
{
	static readonly Color WaterClean = new("#4f8199", 0.35f), WaterDirty = new("#6b5a38", 0.4f), StreakClean = new("#c9e2e8", 0.5f), StreakDirty = new("#cbb786", 0.4f);
	static readonly Color Bubble = new("#f4e8d1"), FloodRed = new("#7a3c22"), DropLit = new("#f0b48a"), DropRed = new("#ad4024"), Plate = new("#d9c9a8"), LampName = new("#d8b98c");
	static readonly string[] BedNames = ["一", "二", "三", "四", "五", "六", "七"];
	// 牆露在外面的那幾邊：往哪邊看、用圖的第幾排。照這個順序疊
	static readonly (int X, int Y, int Row)[] Sides = [(-1, 0, 2), (1, 0, 3), (0, 1, 1), (0, -1, 0)];

	void DrawBack()
	{
		var look = Game.Room.Look;
		var cam = Cam();
		var far = Sheet($"back_{look}_far");
		var mid = Sheet($"back_{look}_mid");
		// 兩層樓高的房間，往下走時背景慢慢往上
		var down = (cam.Y - 1 - Corner().Y) / (World.CellH * Tile);
		var midY = Px(H - 336 + (Game.Room.H > 1 ? 32 * (1 - down) : 0));
		for (var x = 0; x < 2; x++)
			_back.DrawTexture(far, new Vector2(x * W - Mathf.PosMod(Px(cam.X * 0.25), W), -1));
		for (var x = 0; x < 2; x++)
			_back.DrawTexture(mid, new Vector2(x * W - Mathf.PosMod(Px(cam.X * 0.5), W), midY));
		if (look == "still")
			DrawFarWater(cam);
		if (look == "deep")
			for (var i = 0; i < 12; i++)
			{
				var k = Mathf.PosMod(_t * 0.12 + Noise(i, 1), 1);
				Dot(_back, Mathf.PosMod(i * 53 - cam.X * 0.3, W) + Math.Sin(_t + i) * 4, 250 - k * 230, 2, 2, new Color(Bubble, (float)(0.5 * (1 - k))));
			}
	}

	// 水在流的時候，遠處的水一直往右跑
	void DrawFarWater(Vector2 cam)
	{
		var flow = Game.World.Flow;
		var water = Game.World.Clean ? WaterClean : WaterDirty;
		var crest = new Color(water.Lightened(0.5f), 0.5f);
		for (var i = 0; i < 60; i++)
		{
			var top = 218 + Px(Math.Sin(i * 0.9 + _t * (flow ? 3 : 1)) * 1.5);
			Dot(_back, i * 8, top, 8, 270 - top, water);
			Dot(_back, i * 8, top, 8, 1, crest);
		}
		if (!flow)
			return;
		for (var i = 0; i < 22; i++)
		{
			var wide = 22 + Noise(i, 3) * 40;
			var x = Mathf.PosMod(i * 83 + _t * (150 + Noise(i, 5) * 80) - cam.X * 0.4, W + 90) - 80;
			Dot(_back, x, 222 + Noise(i, 7) * 42, wide, 1, Game.World.Clean ? StreakClean : StreakDirty);
		}
	}

	// ---- 站在角色後面的東西 ----

	void DrawBehind()
	{
		var on = _behind;
		DrawDoors(on);
		var bed = 0;
		var machine = -1;
		foreach (var m in Game.World.Markers)
		{
			if (m.Ch == 'y')
				machine++;
			if (m.Room != Game.Room)
				continue;
			var x = m.Tx * Tile + 8;
			var y = (m.Ty + 1) * Tile;
			switch (m.Ch)
			{
				case 'L':
					Put(on, "lamp", x, y + (Game.World.Solid(m.Tx, m.Ty - 1) ? 8 : -4)); // 頭上就是牆的，掛低一點
					break;
				case 'S':
					DrawStation(on, x, y);
					break;
				case 'N':
					Put(on, Game.Taken.Contains(m.Id) ? "card_read" : "card_new", x, y - 12);
					break;
				case 'V':
					DrawValve(on, x, y);
					break;
				case 'D' or 'H' or 'C' or 'j':
					if (Game.Taken.Contains(m.Id) || m.Ch == 'j' && !Game.Taken.Contains("valve"))
						break;
					var up = y - 5 - (Frame(4) % 4 > 1 ? 1 : 0);
					Put(on, m.Ch switch { 'H' => "item_battery", 'C' => "item_shade", _ => "item_dash" }, x, up);
					Put(on, "sparkle", x + 9, up - 13, Frame());
					break;
				case 'T':
					Put(on, Game.Taken.Contains("lever") && !(_act == 'T' && _click == 0) ? "lever_down" : "lever_up", x, y);
					break;
				case 'P':
					for (var py = y - 16; py > Corner().Y; py -= 16)
						Put(on, "pipe", x, py);
					Put(on, "pipe_end", x, y);
					break;
				case 'A':
					if (Game.Taken.Contains("wall") && (!Game.Taken.Contains("met") || Game.Mode == Mode.Tell))
						Put(on, "arang_stand", x - 6, y, Frame(6));
					break;
				case 'W':
					DrawLook(on, x, y);
					break;
				case 'R':
					Put(on, bed == 6 ? "bed_neat" : "bed_messy", x, y);
					Put(on, bed == 6 ? "bell_rust" : Game.Taken.Contains(m.Id) ? "bell_done" : "bell", x - 4, y - 32);
					Dot(on, x + 14, y - 50, 17, 17, Ink);
					Dot(on, x + 15, y - 49, 15, 15, Plate);
					Hud.Text(on, BedNames[bed], x + 22, y - 42, Ink, HorizontalAlignment.Center);
					bed++;
					break;
				case 'y':
					DrawMachine(on, machine, x, y);
					break;
				case 'h':
					var hook = (m.Ty - 5) * Tile - 9;
					Dot(on, x - 1, Corner().Y, 2, hook - Corner().Y, Dark);
					Put(on, "hook", x, hook + 6);
					break;
				case 'q':
					var ceiling = Corner().Y + 5 * Tile;
					Dot(on, x - 1, ceiling, 2, y - 18 - ceiling, Dark);
					Put(on, "lamp7", x, y);
					Hud.Text(on, "七", x, y + 8, LampName, HorizontalAlignment.Center);
					break;
			}
		}
	}

	void DrawDoors(CanvasItem on)
	{
		var at = Corner();
		var right = at.X + Game.Room.W * World.CellW * Tile;
		var ground = at.Y + 15 * Tile;
		var shut = Game.World.Shut;
		switch (Game.Room.Id)
		{
			case "core":
				if (shut.Contains('K'))
					Put(on, "iron_door", right - 16, ground);
				else
					Put(on, "iron_door_open", right - 28, ground);
				break;
			case "door":
				if (shut.Contains('K'))
					Put(on, "iron_door_back", at.X + 16, ground);
				else
					Put(on, "iron_door_open", at.X + 28, ground);
				if (!Game.World.Flood)
					break;
				Dot(on, at.X + 320, ground + 14, 96, 18, FloodRed);
				for (var i = 0; i < 6; i++)
					Put(on, "water_rust", at.X + 328 + i * Tile, ground + 17, Frame());
				break;
			case "beds" when shut.Contains('Y'):
				Put(on, "wood_door", right - 16, ground);
				break;
			case "tap" when shut.Contains('U'):
				Put(on, "debris", at.X + 9 * Tile, ground + 20);
				break;
			case "mouth" when shut.Contains('u'):
				Put(on, "hatch", at.X + 22 * Tile, ground + 16);
				break;
			case "bottom" when shut.Contains('M'):
				Put(on, "grille", right - 16, ground);
				break;
			case "brush":
				if (shut.Contains('J'))
					Put(on, "iron_door", at.X + 16, ground);
				if (shut.Contains('Z'))
					Put(on, $"rust_wall_{Worn(Game.Brush?.Hits ?? 0, Game.WallHits)}", at.X + 8 * Tile, ground);
				break;
		}
		if (shut.Contains('G'))
			Put(on, "gate", Game.Room.Id == "core" ? at.X + 16 : right - 16, ground);
	}

	void DrawStation(CanvasItem on, int x, int y)
	{
		var used = Game.Respawn is { } at && Math.Abs(at.X - x) < 12 && Math.Abs(at.Y - y) < 40;
		Put(on, used ? "station_on" : "station", x, y, Frame());
		if (Game.Room.Look != "plant") // 貓只睡在水廠的充電站
			return;
		var near = Math.Abs(Game.Hero.MidX - x - 40) < 60 && Math.Abs(Game.Hero.Y - y) < 60;
		Put(on, near ? "cat_sit" : "cat_sleep", x + 44, y, Frame(6));
	}

	// 總閥。打開後，後面流下來的是紅色的水。剛轉開的那一下是清的，故事翻到「可是，水是紅的」才變紅
	void DrawValve(CanvasItem on, int x, int y)
	{
		if (!Game.Done || _act == 'V' && _click < 3) // 卡、卡、鬆：一段轉一點
		{
			Put(on, "valve_shut", x, y - 28, _act == 'V' ? _click * 2 : 0);
			return;
		}
		var rows = _act == 'V' ? (int)((_actT - ValveStep * 3) * 28) : 6; // 剛打開的水從上面沖下來
		for (var i = Math.Max(0, 6 - rows); i < 6; i++)
			Put(on, _act == 'V' ? "fall_clean" : "fall", x, y - i * 32, Frame(12));
		var (lit, tone) = _act == 'V' ? (ClearLit, ClearWater) : (DropLit, DropRed);
		for (var i = 0; i < 12; i++)
		{
			var k = Mathf.PosMod(_t * 1.8 + Noise(i, 9), 1);
			Dot(on, x - 18 + Noise(i, 1) * 36, y - 2 - Math.Sin(k * Math.PI) * 9 * Noise(i, 2), 2, 2, i % 3 == 0 ? lit : tone);
		}
		Put(on, "valve_open", x, y - 28, _act == 'V' ? Frame(26) : Straining ? 8 - _click * 2 : Frame(6));
		if (_act != 'V')
			Put(on, "cat_sit", x - 40, y, Frame(6), true); // 貓不肯進宿舍，坐在鐵門外面看著裡面
	}

	// 可以看一看的東西：鐵門間的牆角、廚房的米缸
	void DrawLook(CanvasItem on, int x, int y)
	{
		var finding = Game.Pages == Story.Flee.Found;
		if (Game.Room.Id == "kitchen")
			Put(on, "jar", x, y);
		else if (!Game.Taken.Contains("found") && !finding)
			Put(on, "corner", x, y);
		else if (Game.Day?.N > 3) // 第三天下午，鎮上的人把阿沉抬上去了
			Put(on, "helmet", x - 16, y);
		else
			Put(on, !finding || Game.Page > 3 ? "achen_coat" : "achen", x - 14, y);
	}

	void DrawMachine(CanvasItem on, int i, int x, int y)
	{
		if (Game.Day == null)
		{
			Put(on, "mill_off", x, y);
			return;
		}
		var stop = Game.Nights.ContainsKey(Game.Day.N) ? Game.Day.Stops[i] : 0;
		for (var k = 0; k < Math.Min(12, (int)(stop * 1.2)); k++) // 卡越久，旁邊的鏽越多
			Put(on, "lumps", x + (Noise(k, 3) - 0.5) * (40 + stop * 3), y - Noise(k, 4) * (4 + stop), (int)(Noise(k, 5) * 4));
		Put(on, stop > 0 ? "mill_stop" : "mill_on", x, y, Frame(10));
	}

	// ---- 牆 ----

	void DrawTiles()
	{
		var on = _tiles;
		var r = Game.Room;
		var sheet = $"tiles_{r.Look}";
		int left = r.X * World.CellW, right = (r.X + r.W) * World.CellW - 1, top = r.Y * World.CellH, bottom = (r.Y + r.H) * World.CellH - 1;
		for (var ty = top - 1; ty <= bottom + 1; ty++)
			for (var tx = left - 1; tx <= right + 1; tx++)
			{
				var x = tx * Tile;
				var y = ty * Tile;
				var kind = (int)(Noise(tx, ty) * 4);
				if (tx < left || tx > right || ty < top || ty > bottom) // 外面多補一圈，鏡頭晃出去才不會露出底色
				{
					if (Game.World.At(Math.Clamp(tx, left, right), Math.Clamp(ty, top, bottom)) == '#')
						Region(on, sheet, x, y, new Rect2(Mathf.PosMod(tx, 4) * Tile, Mathf.PosMod(ty, 4) * Tile, Tile, Tile));
					else if (ty > bottom && Game.World.At(tx, ty) == '=') // 掉下去會先踩到的平台，在下面那一間的第一排
						Put(on, "platform", x + 8, y, kind);
					continue;
				}
				switch (Game.World.At(tx, ty))
				{
					case '#':
						Region(on, sheet, x, y, new Rect2(tx % 4 * Tile, ty % 4 * Tile, Tile, Tile));
						foreach (var (sx, sy, row) in Sides)
							if (Game.World.At(tx + sx, ty + sy) != '#')
								Region(on, sheet, x, y, new Rect2(kind * Tile, 64 + row * Tile, Tile, Tile));
						break;
					case '=':
						Put(on, "platform", x + 8, y, kind);
						break;
					case 'X':
						Put(on, "rust_tile", x + 8, y + 16, kind);
						break;
				}
			}
	}
}
