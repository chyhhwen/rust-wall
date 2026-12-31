using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
// 規則裡會動的東西。單位：像素和秒，X、Y 都是左上角。
// T 和名字後面有 T 的是計時，沒有寫的就是倒數到 0。

public enum Mode { Play, Map, Pause, Tell, Got, End, Dead }
public enum Scene { Intro, Card, Talk, Descent, Spill, Rise, Ending, Day, Shut, Out }
public enum Ending { None, Shut, Out }
public enum FoeKind { Crawler, Moth, Turret, Boss }
public enum ShotKind { Drop, Wave }
public enum FxKind { Dust, Steam, Spark, Burst, Splash, Charge }
public enum BossState { Sleep, Wake, Rest, Wind, Charge, Slam, Dying }
public enum BossMove { Charge, Slam, Spit }
public enum RollState { Patrol, Listen, Look, Chase, Drop, Lift, Ask }
public enum BrushState { Scrub, Wind, Charge, Dazed, Stuck }
public enum ValveState { Pull, Look, Swap, Hold }
public enum DayState { None, Hang, Dark }

// 按著的鍵
[Flags]
public enum Keys { None = 0, Left = 1, Right = 2, Up = 4, Down = 8, Jump = 16, Attack = 32, Dash = 64, Cover = 128, Voice = 256, Map = 512, Pause = 1024 }

public class Box
{
	public double X, Y, W, H;
	public double MidX => X + W / 2;
	public double MidY => Y + H / 2;

	public bool Overlaps(Box b) => X < b.X + b.W && X + W > b.X && Y < b.Y + b.H && Y + H > b.Y;
}

public class Body : Box
{
	public double Vx, Vy;
}

// 主角的手感數字
public static class Feel
{
	public const double W = 10, H = 18, Speed = 112, Boost = 430, Accel = 1100, AirAccel = 800, Gravity = 900, Jump = 316, Fall = 360;
	public const double Coyote = 0.09, Buffer = 0.12, DashSpeed = 290, CoveredSpeed = 64, DashTime = 0.18, DashCooldown = 0.4;
	public const double AttackTime = 0.24, Reach = 25, Safe = 1.1;
	public const int Hp = 5;
}

public class Hero : Body
{
	public int Face = 1, Hp = Feel.Hp, MaxHp = Feel.Hp;
	public bool Ground, AirDash = true;
	public double Coyote, Buffer, DashT, DashCd, StunT, AttackT, Swing, SafeT, BoostT;
	public bool HasDash, HasShade, HasBoost;
	public bool Covered; // 正遮著燈
	public bool Out; // 燈滅了
	// 上一格的樣子，用來看格子是不是剛變硬
	public bool WasCovered, WasFlow = true;
	public double WasLevel;
	public List<int> Soft = [];
	// 這一次揮扳手打過的：Foe、Boss，或 "pump"、"pumps"、"rust"
	public List<object> Struck = [];

	public Hero()
	{
		W = Feel.W;
		H = Feel.H;
	}
}

public class Foe : Body
{
	public FoeKind Kind;
	public int Hp;
	public double T, HurtT; // 小怪的 T 往上數，頭目的往下數
	public double Hx, Hy; // 煤蛾的家
}

public class Boss : Foe
{
	public int Face = -1, Turn;
	public BossState State;
	public BossMove? Last; // 正在做或剛做完的那一招
	public bool Asked;
}

public class Shot : Body
{
	public ShotKind Kind;
	public double G, T;
}

public class Drop : Body
{
	public double T;
}

public class Fx
{
	public FxKind Kind;
	public double X, Y;
}

// 點名機。X 是中間，Y 是軌道
public class Roll
{
	public double X, Y, Vx, T, Claw, Goal; // Claw 是爪子放下來多長
	public int Dir = 1;
	public RollState State;
}

public class Brush : Body
{
	public int Dir = -1, Hits, Next; // Next 是下一次要往哪邊衝，0 是還沒有
	public BrushState State;
	public double T, From;
	public bool Told;
}

public class Pump : Box
{
	public int Hits;
	public bool Guard;
	public double JetT = 1;
}

// 地上噴出來的蒸汽，T 往上數，1.1 秒結束
public class Jet
{
	public double X, T;
}

public class Valve
{
	public ValveState State;
	public double T = 0.6, Sealed, Time; // Time 是這一頁唸了多久
	public int Page;
	public bool Told;
}

public class Flee
{
	public double Y, V, T; // 水面在哪裡、每秒漲多少、T 往上數
	public int Knocks;
	public bool Hinted;
}

// 流十天。N 是第幾天，11 是都結束了
public class Day
{
	public int N;
	public double T, Wait = 3, Hold; // T 往上數
	public double[] Stops; // 每台抽水機停了多久，0 是在轉。順序跟 Game.Machines() 一樣
	public DayState State;
	public bool Helped;
}

public record struct Night(double Long, double Every);

public class Msg
{
	public string Text;
	public double T;
}

// 站的地方，會寫進存檔。0 的不寫，所以還沒休息過存成 {}，跟舊檔一樣
public class Spot
{
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double X { get; set; }
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Y { get; set; }
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Vy { get; set; } // 只有逃水時會用
}
