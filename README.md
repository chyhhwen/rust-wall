# 鏽井

![鏽井](.github/images/cover.png)

2D 橫向探索遊戲。地下水廠停了三十年，井口的燈還亮著。你把燈掛在腰上，往下走。

![遊戲畫面](.github/images/play.png)

Godot 4.8，程式是 C#，圖都從一個 Blender 檔算出來。作者 chyhhwen。

從 Microsoft Store 免費下載：<https://apps.microsoft.com/detail/9n6whck5mk3x>（Windows 10 2004 以上、64 位元）

第一章可以直接在瀏覽器玩：<https://chyhhwen.github.io/rust-wall/>（要鍵盤，手機不行）

## 怎麼玩

| 動作 | 鍵盤 | 手把 |
|---|---|---|
| 移動 | ← →（A D） | 左搖桿、十字鍵 |
| 跳，按久跳得高 | 空白鍵（Z） | A |
| 用扳手攻擊 | X（J） | X |
| 使用 | ↑（W） | 上 |
| 從平台往下 | ↓（S） | 下 |
| 衝刺 ＊ | C（Shift） | B |
| 遮燈 ＊ | 按住 V（K） | 按住 LT |
| 放出燈裡的話 ＊ | B | RB |
| 地圖 | M（Tab） | 檢視鍵 |
| 暫停 | Esc | 選單鍵 |
| 靜音 | N | |
| 全螢幕 | F11 | |

＊ 拿到東西或走到那一段才有。

標題按 L（手把 LB）換中文、英文，沒選過就跟系統語言。鍵盤和手把換著用，畫面上寫的鍵會跟著換。

## 設定

標題或暫停時按 O（手把 Y）：音樂、音效、搖桿靈敏度、每個動作的鍵、全部還原。

進度 `save.json` 和設定 `settings.json` 都在 `%APPDATA%\Godot\app_userdata\鏽井`。從 Microsoft Store 裝的，在這個遊戲自己的資料夾，移除時會一起刪掉。

## 改遊戲

先裝兩樣：

- Godot 4.8 的 **.NET 版**（一般版讀不了 C#）
- .NET 10 SDK

用 Godot 匯入這個資料夾，按 F5。

## 打包

在 GitHub 做，自己的電腦不用裝東西：

1. repo 的 **Actions** 頁，左邊選「打包」，按 **Run workflow**
2. 跑完點進那一次，最下面 **Artifacts** 有兩個檔：
   - `RustWell-版本.exe`：點兩下就能玩，Windows 10 以上、64 位元
   - `RustWell-版本.msix`：送 Microsoft Store

exe 沒有簽章，第一次開 Windows 會擋，按「其他資訊」再按「仍要執行」。

msix 要先填 `store/AppxManifest.xml` 的 `Name` 和 `Publisher`，值在 Partner Center 抄。沒填也包得出來，只能在自己的 Windows 11 試裝，用系統管理員開 PowerShell：

```
Add-AppxPackage -Path RustWell-1.0.0.msix -AllowUnsigned
```

## 出新版本

改 `project.godot` 這一行，exe 和 msix 的版本都跟它走：

```
config/version="1.0.1"
```

推上去，再推一個一樣的標籤，就會自己打包：

```
git tag v1.0.1
git push origin v1.0.1
```

標籤和 `config/version` 不一樣會停下來。商店要的第四碼會自動補 0。

## 網頁試玩

只有第一章（水廠），轉開總閥就結束。它是另外一份 Godot 專案，內容已經凍結，正式版改了不用跟著改；正式版是 C#，Godot 4 的 C# 不能匯出成網頁。

第一次要打開 GitHub Pages：repo 的 **Settings → Pages**，**Source** 選 **Deploy from a branch**，**Branch** 選 **main**、**/docs**，按 **Save**。等一兩分鐘，網址是 <https://chyhhwen.github.io/rust-wall/>。之後推到 main 就會自己更新。

在自己的電腦試，不能直接點開 `index.html`，要開一個小伺服器，再用瀏覽器開 <http://localhost:8000>：

```
python -m http.server 8000 -d docs
```

真的要改的話，用 Godot 4.8 的**一般版**（不是 .NET 版）匯入 `docs/source/`，改完從 **專案 → 匯出 → Web** 匯出，蓋掉 `docs/index.html` 那一組檔。匯出範本第一次會請你下載。

進度存在瀏覽器裡，清掉這個網站的資料就沒了，也跟正式版不相通。

## 檔案

- `rules/World.cs`：地圖，直接改字就能改關卡
- `rules/Story.cs`：劇情文字。整個故事在 `STORY.md`
- `rules/Game*.cs`：規則。`Hero` 主角、`Foes` 小怪和老柵、`Machines` 點名機到二號幫浦、`Deep` 井底到結局、`Lost` 倒下留電
- `rules/Things.cs`：手感數字在 `Feel`
- `view/`：畫面、光、轉場、介面
- `Main.cs`：鍵盤、手把、存檔
- `Settings.cs`：設定，按鍵在畫面上叫什麼名字也在這裡
- `Sound.cs`：音效當場合成；哪裡放哪一首也在這裡
- `music/`：九首鋼琴曲
- `text/en.csv`：英文翻譯
- `art/rust_wall.blend`：全部的模型，一個集合是一張圖
- `sprites/`：算出來的圖，不要直接改，下次算圖會蓋掉
- `font/`：俐方體 11 號，授權在 `OFL.txt`。`pad.png` 是手把按鈕的字
- `export_presets.cfg`：匯出設定，單一 exe 一個、商店版一個
- `store/`：商店版要的圖、名稱、`AppxManifest.xml`
- `docs/`：網頁試玩，`docs/source/` 是它的原始碼。打包 exe 和 msix 不會包進去
- `.github/`：打包的流程、這一頁的圖

`rules/` 不碰 Godot，不開遊戲也能單獨編譯、測試。

## 改英文

`text/en.csv` 第一欄是遊戲裡的中文，第二欄是英文，改第二欄。有逗號的句子要用雙引號包起來。

中文改了字，第一欄要跟著改成一樣的，不然英文版那一句會變成中文。

## 改圖

用 Blender 5.3 打開 `art/rust_wall.blend`，改好存檔，在 `art/` 裡執行：

```
blender -b rust_wall.blend -P render.py -- item_dash
```

`--` 後面是集合名稱，可以寫好幾個，不寫就全部重算。每次算都一樣。

圖有三種：

- 機器、敵人、地磚、背景是模型。外框、零件之間的線、磨損和鏽斑會自動加
- 主角、其他人、貓、瀑布、蒸汽、標題字是一格一格上色的平面，用 Blender 的頂點繪製改顏色
- 紙和標題的底圖是收在檔案裡的圖，在 Blender 的影像編輯器裡改

主角站著的樣子就是設計圖上那個小人，標題的大主角是設計圖那張縮小的。

模型的顏色在材質的漸層節點，改那裡就好，用到的地方會一起變。常用的有 `copper` 銅、`leather` 棕、`patch` 深藍綠、`steel` 鐵。

圖示不是算出來的：視窗用根目錄的 `icon.png`，exe 用 `store/icon.ico`，商店用 `store/Assets/`。

## 音樂

九首曲子是為這個遊戲寫的譜，用 AKAI 釋出的公有領域取樣 Splendid Grand Piano（史坦威）彈成聲音。

## 授權

[PolyForm Noncommercial 1.0.0](LICENSE)：可以拿去玩、改、分享，不能拿去賺錢。用到別人的東西在 [THIRD-PARTY.md](THIRD-PARTY.md)。

遊戲不收集資料、不連網，見 [PRIVACY.md](PRIVACY.md)。
