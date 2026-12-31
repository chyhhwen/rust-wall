using System;
using System.Collections.Generic;
using Godot;

// 彈簧：拉開會彈回來，還會過頭一點。身體、背囊、鏡頭、跳出來的框，慢半拍都用這一個。
// hz 是一秒來回幾次（越小越重），damp 是多快停下來（1 就不會過頭）
public record struct Spring(double Hz, double Damp)
{
	public double At, Speed;

	public void Step(double to, double dt)
	{
		var w = Hz * Math.Tau;
		for (; dt > 0; dt -= 1 / 240.0) // 切細一點算，畫面慢的時候才不會飛掉
		{
			var part = Math.Min(dt, 1 / 240.0);
			Speed += ((to - At) * w * w - Speed * 2 * Damp * w) * part;
			At += Speed * part;
		}
	}
}

// 圖都在 sprites/，由 art/rust_wall.blend 算出來。動畫橫排，格與格之間空 2 像素。
public static class Sprites
{
	// 一格多寬多高、有幾格、原點在左下角往右往上幾像素
	readonly record struct Cell(int W, int H, int Count, int X, int Y);

	static readonly Dictionary<string, Cell> Table = ReadTable();
	static readonly Dictionary<string, Texture2D> Loaded = [];

	static Dictionary<string, Cell> ReadTable()
	{
		var table = new Dictionary<string, Cell>();
		foreach (var (id, row) in GD.Load<Json>("res://sprites/sprites.json").Data.AsGodotDictionary<string, int[]>())
			table[id] = new Cell(row[0], row[1], row[2], row[3], row[4]);
		return table;
	}

	// 對齊整數像素。.5 往外進，Mathf.Round 是取偶數，會差一格
	public static float Px(double v) => (float)Math.Round(v, MidpointRounding.AwayFromZero);

	public static Texture2D Sheet(string id)
	{
		if (!Loaded.TryGetValue(id, out var sheet))
			Loaded[id] = sheet = GD.Load<Texture2D>($"res://sprites/{id}.png");
		return sheet;
	}

	// 把一格畫在 (x, y)，這一點是圖的原點，多半是腳底中間
	public static void Put(CanvasItem on, string id, double x, double y, int frame = 0, bool flip = false, Color? tint = null)
	{
		var c = Table[id];
		var from = new Rect2(Mathf.PosMod(frame, c.Count) * (c.W + 2), 0, c.W, c.H);
		on.DrawSetTransform(new Vector2(Px(x), Px(y)), 0, new Vector2(flip ? -1 : 1, 1));
		on.DrawTextureRectRegion(Sheet(id), new Rect2(-c.X, c.Y - c.H, c.W, c.H), from, tint);
		on.DrawSetTransform(Vector2.Zero);
	}

	// 跟 Put 一樣，但身體會歪、會伸縮：腳釘在原地，頭往旁邊 lean 像素（往右是正的）、拉高 tall 像素（負的是壓扁）。
	// 做法是切成一條一條橫的錯開。相鄰兩條只差 1 像素，所以不會裂開；high 以上整塊一起動，臉才不會歪。
	// 拉高就把腿和腰各重複一排，壓扁就各拿掉一排，所以 tall 只有 -2 到 2
	public static void Bend(CanvasItem on, string id, double x, double y, int frame, bool flip, int lean, int tall, int high = 14, Color? tint = null)
	{
		if (lean == 0 && tall == 0)
		{
			Put(on, id, x, y, frame, flip, tint);
			return;
		}
		var c = Table[id];
		var sheet = Sheet(id);
		var left = Mathf.PosMod(frame, c.Count) * (c.W + 2);
		if (flip)
			lean = -lean;
		int hip = high / 4, waist = high * 3 / 4, one = Math.Sign(tall);
		(int X, int Y) At(int r) => ((int)Px(lean * Math.Clamp((r - 1.0) / high, 0, 1)), (r > waist ? one : 0) + (r > hip && tall != one ? one : 0));
		on.DrawSetTransform(new Vector2(Px(x), Px(y)), 0, new Vector2(flip ? -1 : 1, 1));
		var top = c.H - c.Y; // 原點以上有幾排
		for (var from = -c.Y; from < top;)
		{
			var at = At(from);
			var to = from + 1;
			while (to < top && At(to) == at)
				to++;
			// 上面那條拉高了，露出來的一排用這條的頂端補；壓低了，這條的頂端就不畫
			var gap = to < top ? At(to).Y - at.Y : 0;
			var end = to + Math.Min(gap, 0);
			on.DrawTextureRectRegion(sheet, new Rect2(at.X - c.X, -end - at.Y, c.W, end - from), new Rect2(left, top - end, c.W, end - from), tint);
			if (gap > 0)
				on.DrawTextureRectRegion(sheet, new Rect2(at.X - c.X, -to - at.Y - 1, c.W, 1), new Rect2(left, top - to, c.W, 1), tint);
			from = to;
		}
		on.DrawSetTransform(Vector2.Zero);
	}

	// 不看原點，直接從左上角畫一塊
	public static void Region(CanvasItem on, string id, double x, double y, Rect2 from) =>
		on.DrawTextureRectRegion(Sheet(id), new Rect2((float)x, (float)y, from.Size), from);

	public static void Dot(CanvasItem on, double x, double y, double w, double h, Color color) =>
		on.DrawRect(new Rect2(Px(x), Px(y), Px(w), Px(h)), color);

	// 一格一格點出來的直線，才不會有半格的邊
	public static void Line(CanvasItem on, double x1, double y1, double x2, double y2, Color color)
	{
		var n = Math.Max(1, (int)Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1)));
		for (var i = 0; i <= n; i++)
			Dot(on, Mathf.Lerp(x1, x2, (double)i / n), Mathf.Lerp(y1, y2, (double)i / n), 1, 1, color);
	}
}
