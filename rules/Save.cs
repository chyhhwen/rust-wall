using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

// 存檔。欄位名是小寫加底線（boss_dead），跟 GDScript 版寫的一樣，舊的進度讀得進來。
// 舊檔的數字有時候帶小數點（7.0），所以這裡一律 double，用的時候再轉整數。
public class Save
{
	static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

	public Spot Respawn { get; set; }
	// 欄位是 null 就當作沒有
	public List<string> Seen { get; set => field = value ?? []; } = [];
	public List<string> Taken { get; set => field = value ?? []; } = [];
	public List<double[]> Broken { get; set => field = value ?? []; } = [];
	public bool BossDead { get; set; }
	public bool Done { get; set; }
	public double Time { get; set; }
	public double Deaths { get; set; }
	public bool HasDash { get; set; }
	public bool HasShade { get; set; }
	public bool HasBoost { get; set; }
	public double MaxHp { get; set; } = Feel.Hp; // 現在的上限，留在外面的那一格已經扣掉了
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Spot Lost { get; set; }
	public double Day { get; set; }

	// 讀不懂就當作沒有存檔
	public static Save Read(string json)
	{
		try
		{
			return JsonSerializer.Deserialize<Save>(json, Json);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public string Write() => JsonSerializer.Serialize(this, Json);
}
