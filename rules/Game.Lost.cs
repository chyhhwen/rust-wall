// 倒下的代價：在最後站穩的地方留下一格電，上限跟著少一格。走回去碰到就接回來。
// 外面最多只有一格，還沒接回來又倒下，就是那一格換到新的地方。

public partial class Game
{
	public Spot Lost; // 主角站在那裡時的左上角，跟 Safe 一樣。沒有是 null
	// 上一次踩穩的地方。不能用 Safe：換房間時 Safe 是門口，跳進來的話是在半空中
	Spot _stood;

	// 倒下的那一刻就扣、就存檔，在重生前關掉遊戲也賴不掉。
	// 從逃水開始就不留了：一路往上跑，再來是十天，回不了頭
	void LeaveCell()
	{
		if (Taken.Contains("flee") || (Lost == null && Hero.MaxHp == 1))
			return;
		if (Lost == null)
			Hero.MaxHp--;
		Lost = _stood;
		SaveNow = true;
	}

	void TouchCell()
	{
		if (Lost == null || !Hero.Overlaps(new Box { X = Lost.X - 3, Y = Lost.Y, W = 16, H = Feel.H }))
			return;
		TakeCell();
		SaveNow = true;
		Say(Story.Lost.Back);
	}

	// 接回來。逃水開始的時候也會自己回來，不然那段路和後面十天都少一格，又不能回頭去拿
	void TakeCell()
	{
		if (Lost == null)
			return;
		Lost = null;
		Hero.MaxHp++;
		Hero.Hp++;
		Sounds.Add("heal");
		Puff(FxKind.Charge, Hero.MidX, Hero.MidY);
	}
}
