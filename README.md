# JoyGlide

> 一個常駐於系統匣的 Windows 工具，把手把變成鍵盤與滑鼠，讓你用搖桿操作桌面與應用程式。主要為 **ROG Ally / ROG Xbox Ally X** 設計，也支援其他 XInput 手把、DirectInput 手把與 Switch Pro Controller。

`JoyGlide` 讀取控制器輸入，並透過 `SendInput` 把虛擬鍵盤/滑鼠事件送回 Windows。它能應付「用手把瀏覽網頁、操作桌面，進入遊戲時自動暫停並把手把訊號原封不動交還給遊戲」的需求。

---

## 目錄

- [特色](#特色)
- [系統需求](#系統需求)
- [快速開始](#快速開始)
- [編譯](#編譯)
- [執行與操作](#執行與操作)
  - [系統匣右鍵選單](#系統匣右鍵選單)
  - [設定視窗](#設定視窗)
  - [搖桿快捷操作](#搖桿快捷操作)
- [設定檔 `config.json`](#設定檔-configjson)
  - [頂層切換與模式](#頂層切換與模式)
  - [左搖桿 (方向鍵) 行為](#左搖桿-方向鍵-行為)
  - [右搖桿 (滑鼠) 行為](#右搖桿-滑鼠-行為)
  - [Trigger 行為](#trigger-行為)
  - [平滑捲動](#平滑捲動)
  - [按鍵映射 `ButtonMappings`](#按鍵映射-buttonmappings)
  - [應用程式專用映射](#應用程式專用映射)
  - [程式群組 `ProcessGroups`](#程式群組-processgroups)
  - [Layer 2 (`LB` 長按)](#layer-2-lb-長按)
  - [搖桿手勢](#搖桿手勢)
  - [快速鍵選單 `QuickActions`](#快速鍵選單-quickactions)
  - [全螢幕白名單與應用專用模式](#全螢幕白名單與應用專用模式)
  - [ROG Xbox Ally X 開機進入 Xbox 模式](#rog-xbox-ally-x-開機進入-xbox-模式)
  - [Xbox 模式快速啟動](#xbox-模式快速啟動)
  - [Game Mode 組合鍵](#game-mode-組合鍵)
  - [硬體按鈕 (Library / Command Center)](#硬體按鈕-library--command-center)
  - [其他設定](#其他設定)
- [動作類型 (`ButtonAction.Action`)](#動作類型-buttonactionaction)
- [按鍵名稱](#按鍵名稱)
- [輔助模組與檔案](#輔助模組與檔案)
- [疑難排解](#疑難排解)

---

## 特色

- **左搖桿 → 方向鍵 (或 WASD)**:具備角度磁吸、滯後 (hysteresis)、軸鎖、動態重複延遲,終端機中還會自動切換到更嚴格的 Strict Mode。
- **右搖桿 → 滑鼠游標**:支援橢圓形死區、動態平滑、振幅依賴加速度、雙搖桿方向加成/精準、LT/RT 動態速度切換、邊緣加速、慣性滑行等。
- **按鍵完整重映射**:每個按鈕都能映射成按鍵、組合鍵、滑鼠點擊/滾輪、開啟虛擬鍵盤、執行程式等;支援 **雙擊** 觸發第二動作。
- **Layer 2 (`LB` 長按)**:按住 `LB` 時 `A/B/X/Y/RB/Start/D-Pad` 切換到第二組映射,常用於 Ctrl+C / Ctrl+V / 視窗切換等動作;螢幕底部會顯示目前的對應。
- **快速鍵選單 (`LB` 短按)**:在螢幕中央彈出可用十字鍵或左搖桿選擇的格狀選單,內容完全可自訂(虛擬鍵盤、剪貼簿、截圖、功能鍵等)。
- **搖桿手勢**:按住 `LB` 時把搖桿往某個方向推一下(或連推兩個方向)就能觸發快捷鍵,左右搖桿各有一組,可依程式覆寫。
- **拖曳鎖定**:`MouseDragLock` 動作會替你按住滑鼠左鍵,拖曳視窗、檔案或選取文字時不必一路按著 `RB`;按一下 `RB` 就放開。
- **文字輸入**:`TypeText` 動作一次輸入一段預先存好的文字(問候語、信箱、常用指令)。
- **游標快速跳躍**:一個動作就把游標移到視窗中央或螢幕九宮格的某一格,再用右搖桿微調。
- **平滑捲動**:十字鍵捲動以小步距送出,按住會由慢到快加速。
- **螢幕提示**:映射暫停或恢復時在螢幕上方短暫顯示狀態;「按鍵一覽」可隨時叫出目前程式實際生效的全部對應。
- **自動暫停**:`Auto` 模式下若前景是全螢幕遊戲或 Xbox 應用程式,自動暫停映射,把控制器原封不動交還給遊戲。
- **應用程式專用設定**:可為個別程式或程式群組(瀏覽器、終端機、文字編輯器…)設定不同的按鍵、Layer 2、手勢與滑鼠速度。
- **熱重載**:執行中編輯 `config.json` 會自動被偵測並重新載入,不必重啟。
- **設定視窗**:大部分選項可在圖形介面調整,不必手改 JSON。
- **系統匣 UI**:右鍵選單可切換模式、方向鍵 / WASD、選擇生效的手把、開啟設定視窗、設定檔與記錄檔。
- **單一實例**:啟動時會自動終止舊的執行個體,避免重複佔用。

---

## 系統需求

- **作業系統**:Windows 10 / 11 (x64)。
- **執行階段**:[.NET 9.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (含 Windows Desktop)。
- **硬體**:任一 XInput 相容控制器。預設設定與部分功能是為了 **ASUS ROG Ally (`PID 0x1ABE`)、ROG Ally X 與 ROG Xbox Ally X (`PID 0x1B4C`)** 設計。另外支援 DirectInput 手把(軸向對應在 `DInput` 設定)與 Switch Pro Controller(原生 HID,含陀螺儀)。
- **可選**:
  - [GHelper](https://github.com/seerge/g-helper):JoyGlide 會讀取它的狀態,以便在螢幕鍵盤等情況下正確切換 Ally 的硬體 Gamepad/Desktop 模式。自動暫停映射**不**需要 GHelper。
  - Windows 觸控鍵盤:提供 `ShowOSK` 動作所需的 `TabTip.exe` / `IPTip_Main_Window`。

> JoyGlide 啟動時會測試自己是不是 Ally/Ally X(透過 `HidSharp` 列舉 ASUS HID 裝置);若不是,它仍會用 XInput 提供所有按鍵/搖桿功能,只是不會主動切換 Ally 硬體模式。

---

## 快速開始

1. 下載或編譯出 `JoyGlide.exe`。
2. 把整個輸出資料夾(包含 `JoyGlide.exe`、`JoyGlide.dll` 與相依 DLL)放在任意目錄。
3. 雙擊 `JoyGlide.exe` 啟動 — 不會跳出主視窗,只會在系統匣出現圖示。
4. 推動搖桿開始操作。

> 設定檔固定放在 `%APPDATA%\JoyGlide\config.json`,不論從哪個資料夾啟動都讀同一份。第一次啟動若該檔不存在,程式會寫入內建的完整預設設定(與本專案根目錄的 `config.json` 相同,包含 Layer 2、搖桿手勢、程式群組與分組好的快速鍵選單);若執行檔旁或工作目錄已有舊版留下的 `config.json`,則改為搬移那一份。已存在的設定檔不會被覆寫。

---

## 編譯

```bash
# 需求: .NET 9 SDK
cd <repo-root>          # 也就是包含 JoyGlide.csproj 的那個目錄
dotnet build JoyGlide.csproj -c Release
```

可執行檔會在 `bin/Release/JoyGlide.exe`。專案根目錄的 `config.json` 會內嵌進執行檔,作為全新安裝的預設設定。建置前會自動結束正在執行的 JoyGlide(否則檔案被鎖住無法覆寫);不想中斷使用中的程式時,加上 `-p:SkipKillJoyGlide=true` 並指定其他輸出資料夾,見[疑難排解](#效能監測與開發驗證)。
主要 NuGet 相依套件(已記錄在 `JoyGlide.csproj`):

| 套件 | 用途 |
|---|---|
| `HidSharp 2.6.4` | 列舉 ASUS Ally HID 介面,讀取 Library/Command Center 按鍵事件 |
| `System.Management 10.0.8` | 訂閱 `AsusAtkWmiEvent` WMI 事件(目前僅作診斷 log) |

---

## 執行與操作

啟動後只有一個 **系統匣圖示**。把滑鼠移過去會看到以下提示:

```
JoyGlide
模式: 自動 (Auto)        ← 模式: 自動 / 滑鼠 / 手把
狀態: 映射中 (Active)    ← 狀態: 映射中 / 暫停映射 / 手動暫停
前景: chrome             ← 當前前景處理序
```

手把有回報電量時,最後會多一行電量資訊。圖示是一個手把圖案,上面的字母代表目前的 `BaseMode`:

| 字母 | 顏色 | 意義 |
|---|---|---|
| `A` (自動) | 藍/灰 | 自動根據遊戲/全螢幕決定是否暫停 |
| `M` (滑鼠) | 藍/灰 | 永遠嘗試套用鍵盤/滑鼠映射 |
| `G` (手把) | 藍/灰 | 完全不套用映射,把控制器原封不動傳給遊戲 |

圖示為藍色代表 `Active`(正在套用映射),灰色代表 `Suspended`(暫停中)。雙擊圖示可手動暫停或恢復映射。狀態改變時螢幕上方也會短暫顯示提示(`ShowStatusToast`)。

### 系統匣右鍵選單

- **按壓鍵: ArrowKeys / WASD** — 一鍵切換左搖桿方向鍵是 `↑↓←→` 還是 `WASD`。
- **模式** — 切換 `BaseMode`:自動 / 滑鼠 / 手把,會寫回設定檔。
- **生效手把** — 勾選哪些已連接的控制器要由 JoyGlide 處理(全部、個別 XInput 插槽、Switch Pro、DirectInput 裝置)。
- **重載設定檔** — 手動重新讀取 `config.json`(程式本身也會自動偵測檔案變更)。
- **編輯設定檔** — 用 Notepad 開啟 `config.json`。
- **開啟記錄檔** — 用 Notepad 開啟 `%APPDATA%\JoyGlide\helper_log.txt`。
- **重新校正陀螺儀** — 把手把靜置,重新取得陀螺儀的靜止偏移。
- **重置搖桿範圍校準** — 清除已學到的搖桿最大行程。
- **按鍵一覽** — 顯示你剛才使用的那個程式目前生效的全部對應(同 `ShowKeyOverview` 動作),再選一次關閉。不必記得手勢也能叫出來。
- **設定...** — 開啟設定視窗。
- **登入 Windows 時自動啟動** — 勾選後會在「啟動」資料夾(`shell:startup`)建立 JoyGlide 的捷徑,取消勾選則刪除。資料夾裡任何指向目前這個 `JoyGlide.exe` 的捷徑都算數,所以自己手動放的捷徑也會顯示為已勾選,取消時一併移除。在工作管理員把它停用時會顯示為未勾選,重新勾選即可恢復。
- **以系統管理員身分重新啟動** — 只在尚未提升權限時出現。要操作以系統管理員身分執行的視窗時需要。
- **結束程式** — 釋放所有按鍵,卸載鉤子,離開。

### 設定視窗

系統匣選單的「設定...」會開啟圖形設定介面,視窗可調整大小並支援高 DPI。分頁如下:

| 分頁 | 內容 |
|---|---|
| 基本 | 死區、滑鼠速度、按鍵重複的延遲與間隔。 |
| 滑鼠 | 右搖桿游標的曲線、平滑與加速等參數。 |
| Trigger | LT / RT 的輕按與重按門檻。 |
| 進階 | 螢幕鍵盤相關選項、狀態提示、平滑捲動、LT 對重複頻率與游標速度的影響等。 |
| 搖桿校準 | 漂移校正與搖桿範圍。 |
| 手勢 | 左右搖桿的單向手勢與多段手勢。 |
| 按鍵對應 | 全域、Layer 2 與各程式專用的按鍵動作。 |
| 程式群組 | 編輯 `ProcessGroups`。 |
| 生效手把 | 選擇要處理的控制器。 |
| 即時監測 | CPU 佔用與輸入處理耗時,見[疑難排解](#效能監測與開發驗證)。 |

按鍵欄位可以直接輸入文字(例如 `Ctrl+C`),名稱寫法見[按鍵名稱](#按鍵名稱);也可以按欄位旁的 ⌨ 按鈕,在跳出的視窗中按下實際的按鍵來錄製,動作會自動切換為 `KeyPress` 或 `ComboPress`。Win 組合鍵要勾選視窗裡的「加上 Win 鍵」;`Alt+Tab` 這類由系統攔截的組合鍵無法錄製,仍須用文字輸入。

### 搖桿快捷操作

| 操作 | 效果 |
|---|---|
| `Start + Back` 同時按住 0.8 秒 | 切換 Active ↔ 手動暫停(`EnableStartBackToggle` 啟用時),會發出 800/1200 Hz 嗶聲。 |
| `LB` 短按 (< 300 ms) | 開啟「快速鍵選單」中央彈窗(十字鍵或左搖桿選擇、`A` 確認、`B` 取消)。 |
| `LB` 長按 (≥ 300 ms),或按住 `LB` 時按下其他按鍵 | 進入 Layer 2(按住 `LB` 後立刻按其他鍵不必等 300 ms),`A/B/X/Y/RB/Start/D-Pad` 切換到 `Layer2Mappings`,搖桿改為輸入手勢;同時螢幕底部顯示目前 Layer 2 的按鍵與手勢對應。 |
| `L3` (左搖桿下按) | 預設觸發 `ShowOSK`(虛擬鍵盤)。 |
| `R3` (右搖桿下按) | 預設觸發工作檢視(`Win+Tab`)。 |
| 按住 `LB` + `RB` | 範例設定:拖曳鎖定,按住滑鼠左鍵不放;放開 `LB` 後用右搖桿拖曳,按一下 `RB` 放開。 |
| 按住 `LB` + `Start` | 範例設定:`Shift+Tab`,跳回上一個欄位(`Start` 單按是 `Tab`)。 |
| 按住 `LB` + `Back` | 範例設定:`Win+H`,直接開始語音輸入,不必先開螢幕鍵盤(`Back` 單按是切換語言)。 |
| 按住 `LB` + 右搖桿「上→左 / 上→右 / 下→左 / 下→右」 | 範例設定:游標跳到螢幕左上 / 右上 / 左下 / 右下。 |
| 按住 `LB` + 右搖桿「上→下」 | 範例設定:游標跳到目前視窗中央。 |
| 按住 `LB` + 右搖桿「下→上」 | 範例設定:開關「按鍵一覽」。 |

---

## 設定檔 `config.json`

設定檔位於 `%APPDATA%\JoyGlide\config.json`(系統匣選單「編輯設定檔」可直接開啟)。執行期間修改並儲存,程式會在約 0.25 秒內自動重新載入;若 JSON 解析失敗,則保留原本已載入的設定,並以系統匣通知顯示錯誤內容。

同一個資料夾還有 `config.learned.json`,存放程式自動學到的數值(搖桿漂移補償 `LStickDriftOffsetX/Y`、`RStickDriftOffsetX/Y` 與各輸入來源的搖桿行程),一般不需要手動編輯。

> 任何缺失的欄位都會落入 `AppConfig.cs` 中的預設值 — 你只需要覆寫想調整的部分。下面各表的「預設」指的就是這個值;全新安裝寫入的預設設定檔(即專案根目錄的 `config.json`,下文稱「範例設定檔」)有些欄位設得不一樣。

### 頂層切換與模式

| 欄位 | 型別 | 預設 | 說明 |
|---|---|---|---|
| `BaseMode` | `"Mouse" \| "Gamepad" \| "Auto"` | `"Auto"` | 主要工作模式。可從系統匣選單「模式」或設定視窗切換。 |
| `KeyMode` | `"ArrowKeys" \| "WASD"` | `"ArrowKeys"` | 左搖桿映射成 `↑↓←→` 或 `WASD`。可從系統匣選單切換。 |
| `ControlHardwareMode` | bool | `true` | 是否主動把 ROG Ally 切到 Gamepad(1) / Desktop(3) 硬體模式;當虛擬鍵盤或受控應用(如 `tabtip`)前景時強制回 Gamepad,避免硬體搖桿直接被吃掉。 |
| `EnableStartBackToggle` | bool | `true` | 啟用 `Start+Back` 0.8 秒長按切換 Active/手動暫停。 |
| `ShowStatusToast` | bool | `true` | 映射暫停、恢復或切到僅游標模式時，在螢幕上方短暫顯示提示（例如進入遊戲時顯示「映射已暫停」）。提示不會搶走焦點，也不會擋住點擊。 |
| `ShowCursorJumpRing` | bool | `true` | 游標跳躍後，在落點顯示一個約半秒、由大縮小收向游標的藍色圓圈，方便一眼找到游標。圓圈不搶焦點、不擋點擊。 |
| `EnableLeftStickMapping` | bool | `true` | 關閉後左搖桿不再送出方向鍵。 |
| `EnableRightStickMouse` | bool | `true` | 關閉後右搖桿不再移動滑鼠。 |
| `EnableButtonMappings` | bool | `true` | 關閉後所有按鍵映射失效,僅保留 `ShowQuickActions` 永遠可用。 |
| `Deadzone` | int (0–32767) | `8000` | 左搖桿/右搖桿的圓形死區半徑(XInput 座標尺度)。搖桿手勢也以此為中心區。 |
| `MouseYAxisRatio` | double | `0.65` | Y 軸速度乘數,補償螢幕寬高比造成斜線移動的「卡頓感」。設為 `AutoDetectMouseYAxisRatio` 啟用時,會覆蓋為 `height / width`。 |

### 左搖桿 (方向鍵) 行為

| 欄位 | 預設 | 說明 |
|---|---|---|
| `StartAngleThresholdDegrees` | `25` | 從死區出來後,角度必須「卡進」目標方向軸 ±25° 才會按下方向鍵 — 避免斜推誤觸。 |
| `KeepAngleThresholdDegrees` | `65` | 已按下後,只要角度仍在 ±65° 內就不會放開 — 容錯讓你不用精準維持方向。 |
| `LStickAxisSnapRangeDegrees` | `15` | 進入時若角度落在任一目標軸 ±15° 內,直接吸附到該軸。 |
| `EnableLStickAxisLock` | `false` | 按下後鎖定軸向(水平/垂直),橫向推到底要換軸時必須先放開。 |
| `EnableTerminalAxisLock` | `true` | 同上,但只在終端機(`TerminalProcesses`)中啟用 — 終端機切換方向寧可慢也不要誤觸。 |
| `VerticalSectorAngleDegrees` | `110` | 「上/下」扇區總寬度(預設 55° 半寬),「左/右」自動補成 70° 半寬。 |
| `RepeatDelayMs` | `200` | 按下後到第一次重複的延遲(毫秒)。 |
| `RepeatIntervalMs` | `60` | 之後每次重複的間隔(毫秒)。 |
| `EnableLStickDynamicRepeat` | `true` | 動態調整:搖桿推得越深,延遲與間隔越接近最小值(反應越快)。 |
| `LStickRepeatDelayMaxMs` | `400` | 動態模式下的「淺推」起始延遲上限。 |
| `LStickRepeatIntervalMaxMs` | `400` | 動態模式下的「淺推」起始間隔上限。 |
| `TaskSwitcherRepeatDelayMs` / `TaskSwitcherRepeatIntervalMs` | `400` / `160` | 工作檢視 (Win+Tab) 或 Alt+Tab 切換器開啟時,左搖桿「推到底」的重複延遲/間隔 — 切換器每次移動都有動畫,一般速度會衝過頭。淺推時依相同比例放慢(例如一般為 100–250ms 時,這裡變成 160–400ms),所以推桿深淺仍可控制速度。設為 `0` 關閉。 |
| `EnableTerminalStrictMode` | `true` | 終端機中改用更嚴格的閾值。 |
| `TerminalStartAngleThresholdDegrees` | `15` | 終端機專用 `StartAngleThresholdDegrees`。 |
| `TerminalKeepAngleThresholdDegrees` | `45` | 終端機專用 `KeepAngleThresholdDegrees`。 |
| `TerminalRepeatDelayMinMs` / `TerminalRepeatDelayMaxMs` | `300` / `400` | 終端機專用動態重複延遲。 |
| `TerminalRepeatIntervalMinMs` / `TerminalRepeatIntervalMaxMs` | `120` / `400` | 終端機專用動態重複間隔。 |
| `TerminalProcesses` | (見下) | 觸發終端機 Strict Mode 的處理序名稱(小寫、不含副檔名)。 |

`TerminalProcesses` 預設包含:`windowsterminal`, `powershell`, `cmd`, `conhost`, `openconsole`, `bash`, `wsl`, `git-bash`, `mintty`, `tabby`。

### 右搖桿 (滑鼠) 行為

| 欄位 | 預設 | 說明 |
|---|---|---|
| `MouseSpeed` | `20` | 滑鼠移動的「基礎速度」倍率。 |
| `MouseCurveMode` | `"Linear"` | 推桿深度→游標速度的曲線。可選 `Linear` (直線，預設，最直覺) / `Exponential` (用 `MouseSpeedExponent`，大幅推動加速) / `Piecewise` (小幅度低速段 + 大幅度高速段，用 `Piecewise*` 參數) / `SCurve` (平滑兩端、中間近似線性，適合細膩瞄準)。 |
| `MouseSpeedExponent` | `2.5` | 僅在 `MouseCurveMode = "Exponential"` 時使用:`speed = magnitude^exponent * MouseSpeed`。 |
| `MouseAccelerationTime` | `0` | 持續按住搖桿從當前速度線性提升到 `MouseMaxAccelerationMultiplier` 所需秒數;`0` 停用。 |
| `MouseMaxAccelerationMultiplier` | `1.0` | 加速最終乘數。 |
| `MouseSmoothingFactor` | `0.2` | EMA 平滑係數(0 = 無平滑, 越大越平滑)。 |
| `EnableDynamicMouseSmoothing` | `true` | 平滑係數隨推桿深度線性變化(淺推細緻,深推響應)。 |
| `MinMouseSmoothingFactor` / `MaxMouseSmoothingFactor` | `0.05` / `0.85` | 動態平滑範圍。 |
| `PiecewiseMouseThreshold` / `PiecewiseMouseLowSpeedMax` | `0.60` / `0.30` | 兩段曲線的門檻與低速段最大速度比例(僅在 `MouseCurveMode = "Piecewise"` 時使用)。 |
| `EnableAmplitudeDependentAcceleration` | `true` | 加速度乘以「推桿深度超出門檻」的比例,深推才會吃到完整加速。 |
| `MouseAccelerationMagnitudeThreshold` | `0.50` | 上述門檻。 |
| `AutoDetectMouseYAxisRatio` | `true` | 自動用主螢幕解析度計算 Y 軸比例。 |
| `EnableEllipticalDeadzone` | `true` | 死區形狀:啟用 = 對角線距離,較寬容;關閉 = 圓形,較嚴格。 |
| `RStickDeadzoneX` / `RStickDeadzoneY` | `0` | 橢圓死區的 X / Y 半徑;`0` 時沿用 `Deadzone`。 |
| `EnableMouseInertia` | `false` | 放開搖桿後是否慣性滑行一段距離。 |
| `MouseInertiaDeceleration` | `300` | 慣性減速度(像素/秒²)。 |
| `MouseInertiaThreshold` | `5` | 慣性啟動的最低瞬時速度。 |
| `EnableDualStickPrecision` | `false` | 左搖桿也推出去時,滑鼠速度按比例下降(用左搖桿瞄準)。全新產生的設定檔會設為 `true`。 |
| `DualStickPrecisionReductionLimit` | `0.70` | 最大可降低 70%。 |
| `EnableDualStickDirectionalSpeed` | `true` | 同向推雙搖桿時加速,反向推時減速(用於賽車等)。 |
| `DualStickSameDirectionBoostLimit` / `DualStickOppositeDirectionReductionLimit` | `0.50` / `0.70` | 同向加成 / 反向減速上限。 |
| `EnableLtFrequencyScaling` | `true` | 按住 LT 時,按鍵重複與平滑捲動會隨 LT 深度加快。 |
| `LtMaxRepeatRateHz` | `30` | LT 滿壓時的重複頻率上限(次/秒)。重複頻率由基本值線性提高到這個值,不會超過。 |
| `LtDigitalRampMs` | `600` | 扳機是數位式(只有開/關,如 Switch Pro 的 ZL)時,以按住時間代替按壓深度:按住這麼多毫秒後視為滿壓。 |
| `EnableLtMouseSpeedTransition` | `false` | 按住 LT 時滑鼠速度由 `LtMouseDecelFactor` 線性變到 `LtMouseAccelFactor`。 |
| `LtMouseDecelFactor` / `LtMouseAccelFactor` | `1.00` / `2.00` | 上述速度過渡的起點/終點乘數。 |
| `EnableLtSmoothingControl` | `true` | 按住 LT 時平滑係數逐漸變小到 `LtExtremeSmoothingTarget`(深按 → 極致平滑)。 |
| `LtExtremeSmoothingTarget` | `0.03` | LT 滿壓時的目標平滑係數。 |
| `EnableRtMouseSpeedTransition` | `false` | 按住 RT 時滑鼠速度由 `RtMouseDecelFactor` 線性變到 `RtMouseAccelFactor`(範例設定啟用它,用於「壓住右鍵拖曳時變精準」)。 |
| `RtMouseDecelFactor` / `RtMouseAccelFactor` | `1.00` / `2.00` | 上述速度過渡的起點/終點乘數(範例設定為 `0.25` / `1.00`)。 |
| `MouseEdgeBoostThreshold` | `0.95` | 推桿深度超過 95% 時觸發「邊緣加速」。 |
| `MouseEdgeBoostMultiplier` | `1.5` | 邊緣加速乘數。 |
| `AppSpecificMouseSpeed` | `{}` | 給特定處理序覆寫 `MouseSpeed`,例如 `{"chrome": 12, "firefox": 12}`。 |

### Trigger 行為

| 欄位 | 預設 | 說明 |
|---|---|---|
| `TriggerLightThreshold` | `30` | 觸發 `LT` / `RT` 動作的最小按壓深度(0–255)。 |
| `TriggerHardThreshold` | `180` | 觸發 `LT_Hard` 的最小按壓深度。深按時 `LT` 仍生效。`RT` 不會觸發額外動作。 |
| `TriggerDigitalHardDwellMs` | `350` | 數位式扳機沒有深度,改以按住超過這麼多毫秒視為「重按」。 |

### 平滑捲動

`MouseScrollUp/Down/Left/Right` 預設不再每次送出一整格滾輪，而是送出許多小步距：輕點一下仍然剛好捲一格，按住則從慢速開始、逐漸加速。按住 LT 會像加快按鍵重複一樣加快捲動（`EnableLtFrequencyScaling`）。

| 欄位 | 預設 | 說明 |
|---|---|---|
| `EnableSmoothScroll` | `true` | 關閉後恢復舊行為：每次一整格，按住以 `RepeatIntervalMs` 重複。 |
| `SmoothScrollStartSpeed` | `6` | 按住時的起始速度（格/秒）。 |
| `SmoothScrollMaxSpeed` | `36` | 持續按住後的最高速度（格/秒）。 |
| `SmoothScrollAccelMs` | `1800` | 從起始加速到最高速所需的毫秒數（按住約 0.25 秒後才開始加速）。 |
| `SmoothScrollStep` | `30` | 每次送出的最小滾輪量（1–120，120 為一格）；越小越平順。 |
| `SmoothScrollExcludedProcesses` | `[]` | 維持舊式捲動的處理序或程式群組名稱，給無法正確處理小於一格滾輪量的程式使用。 |

### 按鍵映射 `ButtonMappings`

```json
"ButtonMappings": {
  "A": {
    "Action": "KeyPress",
    "VirtualKey": "Enter",
    "Turbo": true,
    "Label": "Enter",
    "DoubleTapAction": {
      "Action": "ShowOSK",
      "Label": "螢幕鍵盤 (double-tap)"
    }
  }
}
```

每個按鍵的物件支援:

| 欄位 | 說明 |
|---|---|
| `Action` | 動作類型,見下節。 |
| `VirtualKey` | 動作為 `KeyPress` 時的單鍵名稱(可寫 `Enter`、`Esc`、`F1`、`Up` 等人類可讀名稱,或純數字 VK 碼)。 |
| `VirtualKeys` | 動作為 `ComboPress` 時的按鍵名稱陣列(由左而右按下、由右而左放開)。 |
| `IsExtended` | 對 `KeyPress`/`ComboPress` 加上 `KEYEVENTF_EXTENDEDKEY` flag,部分鍵(如方向鍵、Win)必要。 |
| `Turbo` | `true` 時按鍵按住會以 `RepeatDelayMs` / `RepeatIntervalMs` 自動重複。 |
| `Label` | 顯示在 overlay / log 中的人類可讀名稱。 |
| `Path` / `Arguments` | 動作為 `RunProcess` 時要啟動的執行檔路徑與參數。 |
| `DoubleTapAction` | 在 400 ms 內第二次按下時觸發的另一個 `ButtonAction`(可巢狀)。 |

可用的按鍵名稱:`A`、`B`、`X`、`Y`、`LB`、`RB`、`LT`、`RT`、`LT_Hard`、`Start`、`Back`、`LStickClick`、`RStickClick`、`DPadUp/Down/Left/Right`,以及斜向的 `DPadLeftUp`、`DPadRightUp`、`DPadLeftDown`、`DPadRightDown`。

範例設定檔的全域映射(`ButtonMappings`):

| 按鍵 | 動作 | Label |
|---|---|---|
| `A` | `KeyPress(Enter)` | Enter |
| `B` | `KeyPress(Esc)` | Escape |
| `X` | `KeyPress(Backspace)` | Backspace |
| `Y` | `KeyPress(Space)` | Space |
| `Start` | `KeyPress(Tab)` | Tab |
| `Back` | `ComboPress(Win+Space)` | 切換語言 (Win+Space) |
| `LB` | `ShowQuickActions` | 快速鍵選單 (按住切換 Layer 2) |
| `LT` | `None` | (無動作;LT 深度仍會驅動重複頻率、平滑度、游標速度等獨立開關) |
| `RB` | `MouseLeftClick` | Mouse L-Click |
| `RT` | `MouseRightClick` | Mouse R-Click |
| `DPad*` | 滑鼠滾輪 4 向(平滑捲動,見上) | Scroll Up/Down/Left/Right |
| `LStickClick` | `ShowOSK` | Virtual Keyboard |
| `RStickClick` | `ComboPress(Win+Tab)` | 工作檢視 (Win+Tab) |
| `LT_Hard` | `None`(保留為佔位按鍵,可改派其他動作) | — |

> 本專案的設計原則(見 `AGENTS.md`):右搖桿永遠是滑鼠游標、`RB` 是滑鼠左鍵、`RT` 是滑鼠右鍵;按鍵配置盡量左右、上下對稱;會影響其他視窗的快捷鍵(`Alt+Tab`、音量等)只在全域定義,不在程式專用映射中覆寫。螢幕鍵盤可見時 `RT` 改為切換輸入法(`EnableOskRtSwitchInputMethod`)。字母輪顯示期間 `RT` 改為大寫切換。

### 應用程式專用映射

`AppSpecificMappings` 是 `處理序名稱或群組名稱 → 按鍵 → 動作` 的雙層字典。當前景處理序名稱(小寫、不含副檔名)或它所屬的[程式群組](#程式群組-processgroups)命中時,該項指定的按鍵會覆寫全域設定,直到焦點離開;沒有指定的按鍵仍走全域 `ButtonMappings`。查找順序是:處理序名稱 → 所屬群組 → 全域。

```json
"AppSpecificMappings": {
  "chrome": {
    "DPadLeftUp":   { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "W"], "Label": "關閉分頁 (Ctrl+W)" },
    "DPadLeftDown": { "Action": "ComboPress", "VirtualKeys": ["Alt",  "Left"] },
    "DPadRightUp":  { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "T"] },
    "DPadRightDown":{ "Action": "ComboPress", "VirtualKeys": ["Alt",  "Right"] }
  },
  "browser": { /* 用群組名稱,一次套用到所有瀏覽器 */ }
}
```

範例設定檔以 `browser` 群組提供十字鍵 4 個斜向的快捷鍵(關分頁、開分頁、上/下一頁)。

> 範例:在 Chrome 中,推 DPad 到左上(`DPadLeftUp`)就會送出 `Ctrl+W`,但其他按鍵仍走全域 `ButtonMappings`。

### 程式群組 `ProcessGroups`

`ProcessGroups` 把多個處理序歸成一個名稱,讓程式專用的設定可以一次套用到整組程式:

```json
"ProcessGroups": {
  "browser":    ["chrome", "firefox", "msedge", "brave", "vivaldi", "opera"],
  "terminal":   ["windowsterminal", "tabby", "wave", "powershell", "pwsh", "wezterm"],
  "texteditor": ["notepad", "zed"]
}
```

群組名稱可以用在 `AppSpecificMappings`、`AppSpecificLayer2Mappings`、各個 `AppSpecific*Gestures*` 與 `SmoothScrollExcludedProcesses`。同一個按鍵若處理序本身和群組都有設定,以處理序為準。範例設定檔定義了 `browser`、`terminal`、`texteditor` 三組,設定視窗的「程式群組」分頁可以編輯。

### Layer 2 (`LB` 長按)

`LB` 按住超過 300 ms 後,`A/B/X/Y/RB/Start/D-Pad*` 切換到 `Layer2Mappings`,螢幕底部顯示目前對應的快捷鍵與手勢。鬆開 `LB` 立即還原。沒有 Layer 2 對應的按鍵維持原本的動作。下面是寫法示意:

```json
"Layer2Mappings": {
  "A":   { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "V"], "Label": "貼上 (Ctrl+V)" },
  "B":   { "Action": "ComboPress", "VirtualKeys": ["Alt",  "F4"], "Label": "關閉視窗 (Alt+F4)" },
  "X":   { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "X"], "Label": "剪下" },
  "Y":   { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "C"], "Label": "複製" },
  "DPadLeft":  { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "Left"],  "Label": "跳字 ←" },
  "DPadRight": { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "Right"], "Label": "跳字 →" },
  "DPadUp":    { "Action": "KeyPress",   "VirtualKey":   "Prior",          "Label": "上一頁" },
  "DPadDown":  { "Action": "KeyPress",   "VirtualKey":   "Next",           "Label": "下一頁" },
  "DPadLeftUp":   { "Action": "KeyPress",   "VirtualKey":   "Home",          "Label": "行首" },
  "DPadRightUp":  { "Action": "KeyPress",   "VirtualKey":   "End",           "Label": "行尾" },
  "DPadLeftDown": { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "Z"],    "Label": "復原" },
  "DPadRightDown":{ "Action": "ComboPress", "VirtualKeys": ["Ctrl", "A"],    "Label": "全選" }
}
```

範例設定檔的全域 Layer 2:`A/B/X/Y` = 貼上 / 關閉視窗 / 剪下 / 複製;十字鍵左右 = 上一個 / 下一個視窗(`Alt+Shift+Tab` / `Alt+Tab`),上下 = 最大化 / 最小化視窗;斜向 = `PageUp` / `PageDown` / 復原 / 重做。

`AppSpecificLayer2Mappings` 與 `AppSpecificMappings` 用法相同(同樣接受群組名稱)。範例設定檔為 `terminal`、`browser`、`texteditor` 群組與 `tabby` 提供專用的 Layer 2 快捷鍵。

> 終端機專用 Layer 2 會與終端機 Strict Mode 一起使用,確保切換方向時不會誤觸。

### 字母輪 (`LB` + 左搖桿)

按住 `LB` 並把左搖桿推向 8 個方向之一,螢幕下方會出現字母輪;每個方向有 4 個字,排列方式就是 `Y`(上)、`X`(左)、`B`(右)、`A`(下)在手把上的位置,按哪一顆就輸入哪一個字。放開 `LB` 字母輪就消失。主要用途是操作 Linux 終端機,所以符號以終端機常用的優先。

| 按住 | 內容 |
|---|---|
| `LB` | 小寫 `a`–`z`,加上 `. - / \| ~ _` |
| `LB` + `RB` | 數字 `0`–`9` 與其餘符號;括號左右對稱(推左 + `A` 是 `(`,推右 + `A` 是 `)`) |
| `LB` + `RT` | 大寫 `A`–`Z`,加上 `,` `?` `^` `` ` `` `%` `+` |

搖桿回到中心時,`Y`/`X`/`B`/`A` 分別送出空白、Backspace、Esc、Enter;按住 `X` 或 `Y` 會連續送出。

- 左搖桿推出去之前,按住 `LB` 仍是一般的 Layer 2(`LB`+`A` 貼上、`LB`+`RB` 拖曳鎖定等照舊)。一旦推出去,`Y`/`X`/`B`/`A`、`RB`、`RT` 就歸字母輪使用,直到放開 `LB`,所以搖桿彈回中心時按到的鍵不會誤觸 Layer 2 快捷鍵。
- 十字鍵、`Start`、`LT` 與右搖桿不受影響。字母輪顯示期間 `RT` 不是滑鼠右鍵;放開 `LB` 後恢復。
- 字母輪啟用時,**左搖桿手勢停用**;`LeftStickGestures` 等設定會保留,關閉字母輪後恢復。範例設定檔把這些動作都放進了下面的快捷輪。

| 欄位 | 預設 | 說明 |
|---|---|---|
| `EnableLetterWheel` | `false`(範例設定檔為 `true`) | 字母輪開關。 |
| `LetterWheelSendKeys` | `true` | 字母與數字以實體按鍵送出,會經過輸入法與 Caps Lock;關閉則全部以文字送出,不經過輸入法。符號一律以文字送出,不受鍵盤配置影響。 |

選區切換與輸入時的震動沿用 `HapticSectorChange` 與 `HapticKeyType`。

### 快捷輪 (`LB` + 右搖桿 + 十字鍵)

按住 `LB` 並把右搖桿推向 8 個方向之一,螢幕下方會出現一張 3×3 的表:外圈 8 格對應搖桿的 8 個方向,每格列出最多 8 個快捷鍵,位置就是十字鍵的方向(上、左、右、下與四個斜向)。右搖桿停在哪一格,按十字鍵的哪個方向就執行那一個。只用到上下左右的格子畫成十字;用到斜向的格子畫成 3×3,標題在正中間。放開 `LB` 表就消失。用十字鍵而不是 `Y`/`X`/`B`/`A`,是因為右手拇指正壓著右搖桿。

每一格是一個主題,標題寫在格子左上角;十字鍵的方向和動作的含義一致(左是上一個或行首,右是下一個或行尾,上是開啟、放大或往上,下是關閉、縮小或往下)。

第 1 頁(範例設定檔的全域版面):

| 右搖桿 | 主題 | 十字鍵 ↑ | 十字鍵 ← | 十字鍵 → | 十字鍵 ↓ |
|---|---|---|---|---|---|
| ↑ | 分頁 | 開新分頁 | 上一分頁 | 下一分頁 | 關閉分頁 |
| → | 瀏覽 | 尋找 | 返回 | 前進 | 重新整理 |
| ↓ | 檔案 | 開啟 | 新增 | 列印 | 儲存 |
| ← | 檢視 | 放大 | | 原始大小 | 縮小 |
| ↖ | 游標 | 游標置中 | | | |
| 中心 | 程式 1–4 | `Win+1` | `Win+2` | `Win+3` | `Win+4` |

游標格另外用到十字鍵的四個斜向:↖ 左上角、↗ 右上角、↙ 左下角、↘ 右下角。

按住 `RB` 會換到第 2 頁,放開就回第 1 頁:

| 右搖桿 | 主題 | 十字鍵 ↑ | 十字鍵 ← | 十字鍵 → | 十字鍵 ↓ |
|---|---|---|---|---|---|
| ↖ | F1–F4 | F1 | F2 | F3 | F4 |
| ↑ | F5–F8 | F5 | F6 | F7 | F8 |
| ↗ | F9–F12 | F9 | F10 | F11 | F12 |
| ← | 按鍵 | Insert | 選單鍵 | PrintScreen | Delete |
| → | 移動 | 檔首 | 行首 | 行尾 | 檔尾 |
| ↓ | 文字 | 刪除後一個字 | 上一個字 | 下一個字 | 刪除前一個字 |
| ↙ | 自訂方向鍵 | `Ctrl+Alt+Shift+↑` | `…+←` | `…+→` | `…+↓` |
| ↘ | 其他 | 全選 | 取代 | 網址列 | 重開分頁 |
| 中心 | 程式 5–8 | `Win+5` | `Win+6` | `Win+7` | `Win+8` |

中心格是右搖桿推出去之後又回到中心的位置。`Win`+數字會切到工作列上第 N 個釘選的程式,所以把常用的程式釘在工作列最前面即可。

格子分成兩種:

- **固定的格子**:第 1 頁的 ←(檢視)、↖(游標)與中心,第 2 頁的 ↖ ↑ ↗(功能鍵)、←(按鍵)、→(移動)、↙(自訂方向鍵)與中心。這些按鍵在每個程式裡都一樣,不做程式專用的覆寫,所以不論前景是哪個程式,位置都不變。游標的五個動作都在這一格:十字鍵斜按到哪個角,游標就到螢幕的那個角;十字鍵上是置中。
- **依程式變化的格子**:第 1 頁的 ↑(分頁／視窗)、→(瀏覽／窗格)、↓(檔案／指令)與 ↗ ↙ ↘(全域留白,給程式專用),第 2 頁的 ↓(文字)、↘(其他)。程式專用的覆寫只放在這幾格,並維持該格的主題,只把按鍵換成該程式裡對應的那一個;例如「上一個字／下一個字」在每個程式都是第 2 頁 ↓ 的 ← 與 →,一般程式送 `Ctrl+←`／`Ctrl+→`,終端機送 `Alt+B`／`Alt+F`。

畫面上顯示的永遠是目前前景程式實際會執行的內容。

| 程式 | 頁 | 右搖桿 | 主題 | 十字鍵 ↑ | 十字鍵 ← | 十字鍵 → | 十字鍵 ↓ |
|---|---|---|---|---|---|---|---|
| 終端機 | 1 | ↑ | tmux 視窗 | 視窗清單 `Alt+/` | 上一個視窗 `Alt+,` | 下一個視窗 `Alt+.` | 回上一個視窗 `Alt+M` |
| 終端機 | 1 | → | 窗格與選單 | `Alt+K` | `Alt+H` | `Alt+L` | `Alt+J` |
| 終端機 | 1 | ↓ | 指令 | 搜尋歷史 `Ctrl+R` | 結束輸入 `Ctrl+D` | 跳目錄 `Alt+C` | 檔案資訊 `Ctrl+G` |
| 終端機 | 2 | ↓ | 指令列 | 刪除後一個字 `Alt+D` | 上一個字 `Alt+B` | 下一個字 `Alt+F` | 刪除前一個字 `Ctrl+W` |
| 終端機 | 1 | ↙ | tmux 指令 | 新增視窗 `Ctrl+B → c` | 上下分割 `Ctrl+B → v` | 左右分割 `Ctrl+B → s` | 關閉窗格 `Ctrl+B → x` |
| 終端機 | 1 | ↘ | 剪貼 | 複製 `Ctrl+Shift+C` | 複製模式 `Ctrl+B → o` | 貼上緩衝區 `Ctrl+B → ]` | 貼上 `Ctrl+Shift+V` |
| 終端機 | 1 | ↗ | tmux 工具 | 放大／還原窗格 `Ctrl+B → z` | | | 指令片段 `Alt+X` |
| 終端機 | 2 | ↘ | 其他 | | | (清空) | |
| 文字編輯器 | 1 | ↓ | 檔案 | | | | 另存新檔 |
| 瀏覽器 | 2 | ↘ | 其他 | | 到首頁 | | |

終端機清空「其他」的 →,因為 `Ctrl+L` 已經在 `LB`+十字鍵右下。

在終端機按住 LB，右搖桿推向左下，再按十字鍵選擇 tmux 指令。`TmuxCommand` 會送出並放開 `Ctrl+B`，再送出 `VirtualKey` 指定的按鍵，任何按鍵名稱都可以（例如 `Z`、`OemCloseBrackets`）。這些格子依前景程式啟用，不會偵測是否已進入 tmux。關閉窗格時若出現確認提示，請自行確認。

其他終端機格子沿用作者的設定。`Alt+,`／`Alt+.` 切換 tmux 視窗，`Alt+H/J/K/L` 在 Neovim 切換窗格、在 nushell 移動補全選單，`Ctrl+Q` 是 tmux-qs，`Alt+X` 是 tmux-qs 的指令片段，`Alt+C` 是 zoxide。

同一個程式裡，快捷輪不重複放已經在 Layer 2 按鍵上的快捷鍵。例如終端機的 `LB`+`A` 對應 `Ctrl+Q`，`LB`+`X` 對應 `Alt+Q`，`LB`+`Y` 對應 `Ctrl+C`（中斷）。

- 右搖桿推出去之前,按住 `LB` 時的十字鍵仍是一般的 Layer 2(`Alt+Tab`、最大化、復原等)。一旦推出去,十字鍵就歸快捷輪使用,直到放開 `LB`;搖桿回到中心時按十字鍵執行的是 `Center:*`(範例設定檔是 `Win+1` 到 `Win+4`),沒有設定就不會執行任何東西。
- 十字鍵斜按(相鄰兩個方向一起按)是該格的斜向格子。斜按時兩個方向不會同時接通,所以**有斜向格子的那一格在放開十字鍵時才執行**:第一個方向接通後 150 毫秒內再接通第二個,就算斜向;只用上下左右的格子仍是按下就執行。相對的兩個方向一起按、或推出搖桿前就已按住的方向,都不會執行。
- 快捷輪啟用時,**右搖桿手勢停用**;`RightStickGestures` 等設定會保留,關閉快捷輪後恢復。
- 字母輪與快捷輪一次只出現一個:先推的那支搖桿為準,直到放開 `LB`。
- 快捷輪顯示期間 `RB` 用來換頁,不是拖曳鎖定;放開 `LB` 後恢復。`Y`/`X`/`B`/`A` 與 `RT` 不受影響。

| 欄位 | 預設 | 說明 |
|---|---|---|
| `EnableShortcutWheel` | `false`(範例設定檔為 `true`) | 快捷輪開關。 |
| `ShortcutWheel` | `{}` | 全域版面。鍵名是「方向:十字鍵」:方向為 `Up`、`UpRight`、`Right`、`DownRight`、`Down`、`DownLeft`、`Left`、`UpLeft` 或 `Center`(搖桿置中),十字鍵為 `Up`、`Left`、`Right`、`Down`、`UpLeft`、`UpRight`、`DownLeft`、`DownRight`;第 2 頁的鍵名前面加 `RB+`,例如 `RB+Up:Left`。值與按鍵映射的動作格式相同。 |
| `AppSpecificShortcutWheel` | `{}` | 依處理序或群組覆寫個別的格子;`"Action": "None"` 可清空一格。會影響其他視窗的快捷鍵不能放在這裡。 |
| `ShortcutWheelTitles` | `{}` | 每一格的標題,鍵名是方向(`Up`、`RB+Left`…)。 |
| `AppSpecificShortcutWheelTitles` | `{}` | 依處理序或群組覆寫標題。 |

```json
"ShortcutWheel": {
  "Up:Left":  { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "Shift", "Tab"], "Label": "上一分頁 (Ctrl+Shift+Tab)" },
  "Up:Right": { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "Tab"], "Label": "下一分頁 (Ctrl+Tab)" }
}
```

畫面上只顯示 `Label` 括號前的文字。版面目前只能在 `config.json` 裡編輯,設定視窗只有開關。

### 搖桿手勢

按住 `LB`(Layer 2)時,左右搖桿不再送出方向鍵或移動游標,而是輸入手勢:把搖桿往某個方向推出去再放回中心,就會觸發對應的動作。連續推兩個以上的方向再放回中心則是「多段手勢」。螢幕底部的面板會即時顯示目前畫出的方向與可用的手勢。這是右搖桿唯一不控制游標的情況。

| 欄位 | 預設 | 說明 |
|---|---|---|
| `EnableStickGestures` | `true` | 手勢總開關。 |
| `ShowStickGestureOverlay` | `true` | 是否顯示手勢提示面板。 |
| `GestureStartThreshold` | `20000` | 搖桿推出多遠(0–32767)才算開始一段筆畫。 |
| `GestureReleaseThreshold` | `12000` | 搖桿回到多近才算放回中心、送出手勢。應小於上一項。 |
| `GestureReversalDwellMs` | `300` | 反向手勢(如 `Down, Up`)穿過中心時最多可停留的毫秒數。只在目前筆畫有綁定反向的後續時生效;此時單獨推該方向會晚這麼久才送出。 |
| `LeftStickGestures` / `RightStickGestures` | — | 單向手勢:`方向 → 動作`,方向為 `Up`、`Down`、`Left`、`Right`。 |
| `LeftStickGestureSequences` / `RightStickGestureSequences` | `[]` | 多段手勢的清單,每項有 `Sequence`(方向陣列)與 `Action`。 |
| `AppSpecificLeftStickGestures` / `AppSpecificRightStickGestures` | `{}` | 依處理序或群組覆寫單向手勢。 |
| `AppSpecificLeftStickGestureSequences` / `AppSpecificRightStickGestureSequences` | `{}` | 依處理序或群組增加或覆寫多段手勢。 |

```json
"RightStickGestureSequences": [
  { "Sequence": ["Up", "Left"], "Action": { "Action": "CursorToTopLeft",  "Label": "游標到左上" } },
  { "Sequence": ["Down", "Up"], "Action": { "Action": "ShowKeyOverview", "Label": "按鍵一覽" } }
]
```

程式專用的手勢只覆寫它有定義的方向或序列,其餘仍沿用全域手勢。範例設定檔的右搖桿全域多段手勢:「右→下」儲存、「上→左 / 上→右 / 下→左 / 下→右」游標跳到四個角落、「上→下」游標到視窗中央、「下→上」按鍵一覽。

### 快速鍵選單 `QuickActions`

`LB` 短按會開啟中央彈窗,以格狀排列 `QuickActions` 陣列中的所有項目(最多 5 欄,列數隨項目數增加)。用十字鍵或左搖桿上下左右選擇、`A` 確認、`B` 取消。範例設定檔外層有 7 個常用項目(工作檢視、切換語言、語音輸入、截圖、剪貼簿、Emoji、滑鼠中鍵),另有「編輯」「視窗」「系統」「功能鍵」四個[子選單](#子選單),合計 35 個動作。

`AppSpecificQuickActions` 會在特定應用的選單後面追加項目(預設為空)。

#### 子選單

項目太多時可以分組:把 `Action` 設為 `Submenu`,並在 `Items` 放入該組的項目。選到它按 `A` 會進入子選單,`B` 回到上一層(在最上層才是關閉選單),回到上一層時游標停在原本那一格。標題列會顯示目前所在的路徑,子選單項目的名稱後面有 `▸`。子選單裡還可以再放子選單。

```json
"QuickActions": [
  { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "C"], "Label": "複製" },
  {
    "Action": "Submenu",
    "Label": "功能鍵",
    "Items": [
      { "Action": "KeyPress", "VirtualKey": "F1", "Label": "F1" },
      { "Action": "KeyPress", "VirtualKey": "F2", "Label": "F2" }
    ]
  }
]
```

`Submenu` 只在快速鍵選單裡有作用,綁在按鍵或手勢上不會有任何效果。

預設包含的特殊動作(由 `ExecuteButtonAction` 處理):

| `Action` | 效果 |
|---|---|
| `ShowQuickActions` | 開啟快速鍵選單(永遠啟用,即使在 Gamepad 模式)。 |
| `ShowOSK` | 透過 `ITipInvocation` COM 或 `TabTip.exe` / `osk.exe` 切換觸控虛擬鍵盤。 |
| `ShowCustomKeyboard` | 開啟 JoyGlide 自製的螢幕小鍵盤,開啟期間手把輸入用來操作它。 |
| `RunProcess` | 啟動 `Path` 指定的執行檔,並傳入 `Arguments`。 |
| `CalibrateStick` | 開始 1.5 秒的搖桿漂移校正,自動寫回 `RStickDriftOffsetX/Y` 與 `LStickDriftOffsetX/Y`。 |
| `ShowKeyOverview` | 顯示「按鍵一覽」：目前前景程式實際生效的全部對應（按鍵、十字鍵、按住 LB 的第 2 層、搖桿手勢），程式或群組專用的對應以橘色標示。再按一次關閉，切換到其他程式或 20 秒後自動關閉；畫面不搶焦點、不擋點擊。 |
| `CursorToWindowCenter` | 把游標直接移到目前視窗（在螢幕上可見部分）的中央；沒有視窗時移到螢幕中央。 |
| `CursorToTopLeft` / `CursorToTop` / `CursorToTopRight` / `CursorToLeft` / `CursorToCenter` / `CursorToRight` / `CursorToBottomLeft` / `CursorToBottom` / `CursorToBottomRight` | 把螢幕分成 3×3 九宮格，游標直接跳到該格的中央。多螢幕時以目前視窗所在的螢幕為準。 |

`MouseDragLock`（拖曳鎖定）也可以放在這裡或綁在 Layer 2 按鍵、搖桿手勢上。範例設定檔把它綁在 `LB`+`RB`。觸發後滑鼠左鍵會保持按住，螢幕上方顯示「拖曳鎖定」；用右搖桿把東西拖到目的地後，按一下 `RB` 或再觸發一次就會放開。也可以先按住 `RB` 開始拖曳、觸發鎖定後再放開 `RB`。映射暫停、開啟快速鍵選單或切到遊戲時會自動放開，左鍵不會卡住。

`TypeText`（文字輸入）可以把常用的句子、信箱或指令做成一個動作，放在快速鍵選單、Layer 2 按鍵或搖桿手勢上:

```json
{ "Action": "TypeText", "Label": "問候語", "Text": "您好，\n謝謝您的來信。" }
```

文字以 Unicode 輸入，中文、符號與 Emoji 都可以，不需要切換輸入法。一次最多 2000 個字元。在設定視窗的參數欄裡，換行寫成 `\n`、Tab 寫成 `\t`、反斜線寫成 `\\`。文字以明碼存在 `config.json`，請不要拿來存密碼；記錄檔只會記下字數，不會記下內容。

游標跳躍的用途是長距離移動時先跳到大致位置，再用右搖桿微調。跳躍後落點會出現一個收向游標的提示圈（`ShowCursorJumpRing`）。這些動作不需要參數，可以綁在 Layer 2 按鍵、搖桿手勢或快速鍵選單；範例設定檔把四個角落、視窗中央與按鍵一覽綁在右搖桿多段手勢上（見[搖桿手勢](#搖桿手勢)）。

### 全螢幕白名單與應用專用模式

| 欄位 | 說明 |
|---|---|
| `FullscreenWhitelist` | 全螢幕時仍套用鍵鼠映射的處理序清單，預設為 `chrome`、`firefox`、`chatgpt`。 |
| `AppSpecificModes` | 以小寫處理序名稱（不含 `.exe`）指定 `Mouse` / `Gamepad` / `Auto`，覆寫 `BaseMode`。 |

手動暫停優先。螢幕鍵盤可見時，JoyGlide 會保持鍵鼠轉譯，即使前景是遊戲或設定為 `Gamepad`。關閉鍵盤後，依應用程式設定及全域模式恢復操作。`Mouse` 強制開啟映射，`Gamepad` 暫停一般映射。`Auto` 在桌面遇到無標題列且覆蓋整個螢幕的視窗時暫停，白名單、桌面系統程序及已有專用設定的程式除外。

### ROG Xbox Ally X 開機進入 Xbox 模式

1. 確認 Windows「設定 → 應用程式 → 啟動」已有 JoyGlide。若沒有，在系統匣選單勾選「登入 Windows 時自動啟動」。
2. 在「設定 → 遊戲 → XBOX 模式」選擇 Xbox 為主畫面應用程式，開啟「啟動時進入 XBOX 模式」。
3. 點選同頁的「啟動應用程式」，把 JoyGlide 設為「登入時啟動」。選「退出桌面時啟動」會延至第一次進入 Windows 桌面。詳見 [Microsoft 的啟動說明](https://support.microsoft.com/en-us/servicing/os/windows/docs/2025/10/windows-gaming-full-screen-experience)。
4. 保留 JoyGlide 的 `Auto` 模式，讓內建控制器提供原生手把訊號。避免同時在其他工具啟用搖桿轉滑鼠。

JoyGlide 依前景視窗決定是否轉譯手把輸入。**Xbox 應用程式在前景時，所有操作都交給 Xbox 原生手把控制**，在 Windows 桌面和 Xbox 模式都適用。Xbox 留在背景不會影響其他程式。

Xbox 模式下，背景程式有時會收到已連線但所有按鍵和搖桿都為零的 XInput 讀數。JoyGlide 會透過隱藏視窗接收 ROG Xbox Ally X 內建手把（`0B05:1B4C`、`MI_05&IG_00`）的 Windows Raw Input。當 XInput 全為零時，使用這份手把資料，仍套用下方的前景規則。回到桌面後會取消這項註冊。

若游標和按鍵都沒反應，先切到 ChatGPT 或 Chrome，推動右搖桿，再查看 `%APPDATA%\JoyGlide\helper_log.txt`（系統匣選單「開啟記錄檔」）。`[AllyRaw] Gamepad input sink enabled=True` 代表註冊成功，`[Source]` 切換至 `RawInput(Ally)` 及 `[AllyRaw] First active gamepad input` 可確認備援已收到操作。此介面使用 [Windows XUSB 的共用扳機軸](https://learn.microsoft.com/en-us/windows/win32/xinput/directinput-and-xusb-devices)，LT 和 RT 同時按住時會互相抵消，單獨按下仍各自套用原本的映射。

JoyGlide 在啟動時及約每 200 毫秒查詢一次 [Windows Xbox 模式狀態](https://learn.microsoft.com/en-us/windows/win32/api/gamingexperience/nf-gamingexperience-isgamingfullscreenexperienceactive)。Xbox 模式下的自動判斷如下。

| 前景 | JoyGlide 的操作 |
|---|---|
| Xbox 應用程式（首頁、遊戲庫及同程序的雲端遊戲） | 停用 JoyGlide 鍵鼠映射、陀螺儀滑鼠、快速啟動及全域組合鍵。 |
| Chrome、Tabby、ChatGPT、瀏覽器、終端機、文字編輯器群組及白名單程式 | 切到前景就恢復完整鍵鼠映射。 |
| Game Bar | 保留原生導航。可用右搖桿移動指標、RB 左鍵、RT 右鍵及 LB + View 快速啟動。 |
| 無邊框全螢幕遊戲、路徑含 `\SteamApps\common\` 或 `\XboxGames\` 的遊戲 | 暫停一般映射，保留 `GameModeMappings`。離開遊戲後按新前景恢復。 |
| 螢幕鍵盤 | 依原有規則操作，RT 只在開啟輸入法切換選項時改為切換輸入法。 |

遊戲辨識依視窗與安裝路徑推斷。若視窗化遊戲未被辨識，請在 `AppSpecificModes` 指定 `Gamepad`。全螢幕工具誤被暫停時可指定 `Mouse`。Xbox 應用程式本身優先使用原生操作，無法以 `Mouse` 或白名單覆寫。

驗證時，從 Xbox 首頁開啟 Chrome，再返回首頁。檢查 `%APPDATA%\JoyGlide\helper_log.txt`，應看到 `[XboxMode] Active=True`，切入 Chrome 時 `MappingActive=False->True`，回到 `xboxpcapp` 時 `MappingActive=True->False`。

### Xbox 模式快速啟動

在 Windows Xbox 模式中，先開啟 **Game Bar**，或切到已啟用鍵鼠映射的程式。**按住 LB，再按 View（Back，兩個重疊方框）**，接著放開兩鍵。Xbox 首頁與遊戲庫不會回應這個組合鍵。

1. 用方向鍵或左搖桿選擇 **Chrome、Tabby、ChatGPT**。
2. 按 **A** 啟動，按 **B** 取消。也可以用右搖桿移動指標，再按 **RB** 點選，或直接觸控。

選單透過 Windows 開始功能表的應用程式識別碼啟動已安裝的程式。若啟動失敗，請檢查 `helper_log.txt` 中的 `[XboxLauncher]` 記錄。ChatGPT 已加入全螢幕白名單，Tabby 在 Xbox 模式下套用終端機群組設定。

切回 Xbox 應用程式或桌面、暫停映射、進入 Gamepad 模式或開啟螢幕鍵盤時，快速啟動選單會關閉。

### Game Mode 組合鍵

`GameModeMappings` 可在一般映射暫停時使用，例如在遊戲中按 Back+X 觸發 Alt+R。請保留 LB + View 給 Xbox 模式快速啟動。

```json
"GameModeMappings": [
  {
    "TriggerButtons": ["Back", "X"],
    "Action": { "Action": "ComboPress", "VirtualKeys": ["Alt", "R"], "Label": "Alt+R" }
  }
]
```

按下規則是「`TriggerButtons` 全部按著」時觸發,放開任一鍵立刻 release,與一般按鍵的滯後無關。

### 硬體按鈕 (Library / Command Center)

ROG Ally / Ally X 在機身上有獨立的 **Library** 與 **Command Center** 實體按鍵。Windows 預設會用它們開啟 Armoury Crate 的兩個 overlay。JoyGlide 提供兩個選項來攔截:

| 欄位 | 型別 | 說明 |
|---|---|---|
| `LibraryButtonVK` | uint (0 = 關閉) | Library 按鍵的虛擬鍵碼。預設 0,只記錄診斷 log(`helper_log.txt` 內的 `[KeyboardHook] VK=0x...`)讓你找到正確代碼。 |
| `CommandCenterButtonVK` | uint (0 = 關閉) | Command Center 按鍵的虛擬鍵碼。 |
| `LongPressLibraryAction` | `ButtonAction` | Library 按住 ≥ 800 ms 觸發。全新產生的設定檔為 `KeyPress(Win)`(開啟開始功能表)。 |
| `LongPressControlCenterAction` | `ButtonAction` | Command Center 按住 ≥ 800 ms 觸發。全新產生的設定檔為 `KeyPress(Win)`。 |

識別步驟:

1. 把 `LibraryButtonVK` 與 `CommandCenterButtonVK` 留為 0,啟動 JoyGlide。
2. 開啟 `helper_log.txt`,按一下兩個按鍵,找到 `VK=0xXX` 的特殊/媒體鍵值。預設只記錄掃描碼為 0 的合成按鍵（ASUS 驅動送出的就是這種）；實體鍵盤的 Shift/Ctrl/Alt 與標點只在 `EnableVerboseLogging = true` 時才會記錄。
3. 填回 `config.json`,`LongPressLibraryAction` / `LongPressControlCenterAction` 就能攔截長按。

> 短按(< 800 ms)會被 JoyGlide 忽略(讓 Windows / ASUS 該開什麼就開什麼);長按才會執行自訂動作。

### 其他設定

下列功能在設定視窗都有對應的選項,這裡只列出主要開關:

| 欄位 | 預設 | 說明 |
|---|---|---|
| `ActiveControllers` | `["All"]` | 要處理哪些控制器;可從系統匣「生效手把」或設定視窗勾選。 |
| `DInput` | — | DirectInput 手把的軸向對應與死區(左右搖桿、扳機各用哪個軸)。 |
| `DpadDebounceMs` | `30` | 十字鍵方向變更及放開都需穩定這麼多毫秒才生效，避免按鍵彈跳造成重複觸發。`0` 關閉。 |
| `EnableHaptics` / `HapticIntensity` | `true` / `0.5` | 震動回饋總開關與強度;各種事件另有 `Haptic*` 個別開關。 |
| `EnableGyroMouse` | `false` | Switch Pro Controller 的陀螺儀滑鼠;啟動方式由 `GyroActivationMode` 決定(`AlwaysOn`、`HoldToActivate`、`HoldToPause`、`LTwithRStick`),其餘 `Gyro*` 欄位調整靈敏度、平滑與加速。 |
| `EnableAllyGyro` | `true` | ROG Ally 內建陀螺儀微調游標:把 LT 壓到底(`AllyGyroRequireLtBottom`)時,傾斜或轉動機身可細微移動游標。 |
| `EnableOskRtSwitchInputMethod` | `true` | 螢幕鍵盤可見時,`RT` 改為切換輸入法而不是滑鼠右鍵。 |
| `EnableOskCursorPrecision` / `OskCursorSpeedMultiplier` | `true` / `0.4` | 游標移到螢幕鍵盤上時自動減速,方便對準按鍵。 |
| `EnableVerboseLogging` | `false` | 在記錄檔寫入更詳細的診斷訊息。 |

螢幕鍵盤本身不接受手把輸入,JoyGlide 的做法是在鍵盤開啟時維持鍵鼠轉譯:右搖桿移動游標、`RB` 點按鍵、`A/B/X/Y` 照常送出 `Enter` / `Esc` / `Backspace` / `Space`。

---

## 動作類型 (`ButtonAction.Action`)

| `Action` | 必要欄位 | 行為 |
|---|---|---|
| `None` | — | 不做任何事(用於佔位或「把按鍵交還給遊戲」)。 |
| `KeyPress` | `VirtualKey` | 按住/放開單一按鍵。`Turbo=true` 時自動重複。 |
| `ComboPress` | `VirtualKeys[]` | 按住/放開一組按鍵;按下從左到右、放開從右到左。 |
| `MouseLeftClick` / `MouseRightClick` / `MouseMiddleClick` | — | 滑鼠三鍵 down/up。 |
| `MouseScrollUp` / `MouseScrollDown` | — | 按住時持續滾輪(垂直);預設為[平滑捲動](#平滑捲動)。 |
| `MouseScrollLeft` / `MouseScrollRight` | — | 按住時持續滾輪(水平,使用 `MOUSEEVENTF_HWHEEL`);同樣適用平滑捲動。 |
| `ShowQuickActions` | — | 開啟快速鍵選單 overlay。 |
| `TypeText` | `Text` | 把 `Text` 的內容直接輸入到目前視窗,不受鍵盤配置與輸入法影響;換行會送出 `Enter`,Tab 字元送出 `Tab`。 |
| `Submenu` | `Items[]` | 只用在快速鍵選單:選取後進入 `Items` 裡的下一層項目。 |
| `ShowOSK` | — | 切換觸控虛擬鍵盤。 |
| `ShowCustomKeyboard` | — | 開啟自製的螢幕小鍵盤。 |
| `MouseDragLock` | — | 拖曳鎖定:按住滑鼠左鍵不放,用右搖桿拖曳;再觸發一次或按一下 `RB` 放開。 |
| `ShowKeyOverview` | — | 開關「按鍵一覽」:目前前景程式實際生效的全部對應。 |
| `CursorToWindowCenter` | — | 游標移到目前視窗中央。 |
| `CursorToTopLeft` … `CursorToBottomRight` | — | 游標跳到螢幕九宮格的某一格(共 9 個動作,名稱見[快速鍵選單](#快速鍵選單-quickactions)一節的表格)。 |
| `RunProcess` | `Path`, `Arguments` | 啟動外部程式(使用 `UseShellExecute=true`)。 |
| `CalibrateStick` | — | 立刻開始 1.5 秒的搖桿漂移校正。 |

---

## 按鍵名稱

`VirtualKey` / `VirtualKeys` 接受下列任一形式:

- 友善名稱:`Enter`, `Tab`, `Space`, `Esc`, `Backspace`, `Up`, `Down`, `Left`, `Right`, `Home`, `End`, `Prior` (Page Up), `Next` (Page Down), `Insert`, `Delete`, `Win`, `Shift`, `Ctrl`, `Alt`, `F1`–`F24`, `LeftMouse` 等。
- 純數字 VK 碼(10 進位):例如 `91` = 左 `Win`, `13` = `Enter`。
- 任何 `System.Windows.Forms.Keys` 列舉成員,大小寫不敏感。

`JsonConverters.cs` 內的 `StringOrIntConverter` 會自動把數字或字串都接受成 `string`。

---

## 輔助模組與檔案

| 檔案 | 用途 |
|---|---|
| `Program.cs` | 共用狀態欄位、`Main`、看門狗、主輪詢迴圈 `PollControllerLoop`。以下 `Program.*.cs` 都是同一個 `partial class Program`。 |
| `Program.PollLoop.cs` | 讀取各類手把、Start+Back 切換、完整映射、按鍵重複與電量檢查。 |
| `Program.Config.cs` | 搖桿校準取樣、套用校準資料與 DirectInput 軸設定。 |
| `Config/ConfigurationDefaults.cs`、`Config/ConfigurationBuilder.cs` | 首次啟動時匯入舊設定或內嵌預設檔，合併設定、遷移版本、檢查按鍵規則並解析按鍵。 |
| `Config/ConfigurationService.cs` | 管理預覽、儲存快照與外部重載。背景執行緒每 250 ms 檢查設定與校準檔，獨立合併待寫資料，以暫存檔取代原檔。輪詢執行緒在兩輪之間套用設定。 |
| `Logic/GHelperMonitor.cs`、`Logic/BeepQueue.cs` | 每 200 ms 在背景更新 G-Helper 狀態，另以有限容量佇列依序播放提示音。 |
| `Program.Buttons.cs` | 按鍵處理、Layer 2、Game Mode 組合鍵、`ExecuteButtonAction`、釋放所有按鍵。 |
| `Program.KeyParsing.cs` | 把設定檔中的按鍵名稱解析成虛擬鍵碼。 |
| `Program.LeftStick.cs` | 左搖桿方向鍵與磁吸。 |
| `Program.RightStick.cs` | 右搖桿滑鼠、陀螺儀滑鼠、LT/RT 速度係數。 |
| `Program.Gestures.cs` | Layer 2 搖桿手勢辨識。 |
| `Program.LetterWheel.cs` | 字母輪的輸入處理與顯示。 |
| `Program.ShortcutWheel.cs` | 快捷輪的輸入處理與顯示。 |
| `Program.Overlays.cs` | 狀態提示、按鍵一覽、Layer 2 提示、快速鍵選單、自製鍵盤的顯示與輸入。 |
| `Program.Foreground.cs` | 前景視窗與程序判斷、全螢幕偵測、模式決定、游標跳躍。 |
| `Program.Osk.cs` | 螢幕鍵盤偵測、游標減速、輸入法切換。 |
| `Program.Asus.cs` | ASUS WMI 事件與 HID 監聽。 |
| `Program.SwitchPro.cs` | Switch Pro 控制器的原生 HID 監聽。 |
| `Program.ControllerStatus.cs` | 震動回饋與電量狀態。 |
| `Program.KeyboardHook.cs` | 低階鍵盤掛鉤（Library / Command Center 鍵）。 |
| `Program.Logging.cs` | 記錄檔寫入、輪替、控制器診斷快照。 |
| `Config/AppConfig.cs` | `config.json` 對應的強型別設定類別。 |
| `Config/ButtonAction.cs` | 按鍵動作模型。 |
| `Config/KeyMapping.cs` / `Config/Direction.cs` / `Config/AxisPreference.cs` | 左搖桿方向鍵模型。 |
| `Config/GameModeComboMapping.cs` | 任意模式皆觸發的組合鍵模型。 |
| `Config/JsonConverters.cs` | 接受 `string` 或 `int` 的 JSON 轉換器,讓 `VirtualKey` 兩種寫法都合法。 |
| `Config/HelperMode.cs` | `Mouse` / `Gamepad` / `Auto` 三種模式列舉。 |
| `Config/LearnedConfig.cs` | `config.learned.json` 的模型(漂移補償、搖桿行程)。 |
| `Config/ConfigurationSnapshot.cs` | 設定的完整複本,供設定視窗的草稿與還原使用。 |
| `Logic/ForegroundPolicy.cs` | 依模式與前景程式決定映射範圍(完整 / 僅游標 / 暫停)。 |
| `Logic/SmoothScroller.cs` | 平滑捲動的步距與加速計算。 |
| `Logic/CursorJump.cs` | 游標跳躍動作的目標位置計算。 |
| `Logic/StatusToast.cs` | 狀態提示的文字與顯示時機。 |
| `Logic/KeyOverview.cs` | 組出「按鍵一覽」的內容(套用程式與群組覆寫後的結果)。 |
| `Logic/CursorJumpRing.cs` | 游標跳躍提示圈的時間與大小。 |
| `Logic/DragLock.cs` | 拖曳鎖定的狀態:何時按住、何時放開滑鼠左鍵。 |
| `Logic/QuickActionMenu.cs` | 快速鍵選單的導覽狀態與子選單路徑。 |
| `Logic/LetterWheel.cs` | 字母輪:版面、方向判定與按鍵對應的字。 |
| `Logic/ShortcutWheel.cs` | 快捷輪:格子的命名與標籤。 |
| `Logic/TextTyping.cs` | `TypeText` 動作:文字轉成要送出的字元與按鍵。 |
| `Logic/KeyCapture.cs` | 把錄製到的按鍵轉成設定用的按鍵名稱。 |
| `Logic/StartupShortcut.cs` | 「登入時自動啟動」:啟動資料夾捷徑的建立、辨認與刪除。 |
| `Logic/LtTuning.cs` / `Logic/TriggerState.cs` | LT 深度換算與類比 / 數位扳機的輕按、重按判斷。 |
| `Logic/MouseCurve.cs` | 推桿深度到游標速度的曲線。 |
| `Logic/` 其餘檔案 | 陀螺儀、搖桿範圍校準、十字鍵防彈跳、Xbox 模式輸入閘、輪詢效能與看門狗等獨立邏輯,多數有對應的單元測試(`Tests/`)。 |
| `PInvoke/XInputNative.cs` | `XInputGetState` 與 `XINPUT_STATE` / `XINPUT_GAMEPAD` 結構。 |
| `PInvoke/InputSimulator.cs` | 透過 `SendInput` 送出鍵盤/滑鼠事件。 |
| `PInvoke/TipInvocation.cs` | 呼叫 Windows 內建的 `ITipInvocation` COM 介面切換觸控鍵盤。 |
| `PInvoke/DInputDevice.cs` | DirectInput 手把的列舉與讀取。 |
| `PInvoke/AllyRawInput.cs` / `PInvoke/XboxModeMonitor.cs` | Xbox 模式下以 Raw Input 讀取內建手把,以及 Xbox 模式狀態查詢。 |
| `Hardware/AsusHardwareController.cs` | 透過 `HidSharp` 把 Ally 切到 Gamepad(1) / Desktop(3) 硬體模式。 |
| `UI/TrayApplicationContext.cs` | 系統匣圖示、右鍵選單、托盤提示文字。 |
| `UI/AppIcon.cs` | 程式圖示與系統匣動態圖示的繪製。 |
| `UI/SettingsForm.cs` | 設定視窗。 |
| `UI/OverlayForm.cs` | 所有覆蓋視窗的共用基底:無邊框、置頂、不進工作列、不搶焦點,可選擇點擊穿透。 |
| `UI/QuickActionOverlay.cs` | `LB` 短按叫出的中央快速鍵選單。 |
| `UI/Layer2HintOverlay.cs` | `LB` 長按時底部中央顯示的 Layer 2 提示列。 |
| `UI/StickGestureOverlay.cs` | 搖桿手勢的即時提示面板。 |
| `UI/StatusToastOverlay.cs` | 映射暫停 / 恢復時螢幕上方的狀態提示。 |
| `UI/KeyOverviewOverlay.cs` | 「按鍵一覽」畫面。 |
| `UI/CursorJumpRingOverlay.cs` | 游標跳躍後收向游標的提示圈。 |
| `UI/KeyCaptureDialog.cs` | 設定視窗的「錄製按鍵」對話框。 |
| `UI/LetterWheelOverlay.cs` | 字母輪的畫面。 |
| `UI/ShortcutWheelOverlay.cs` | 快捷輪的畫面。 |
| `UI/CustomKeyboardOverlay.cs` | 自製的螢幕小鍵盤。 |
| `%APPDATA%\JoyGlide\config.json` | 使用者設定檔。 |
| `%APPDATA%\JoyGlide\config.learned.json` | 程式自動學到的數值(漂移補償、搖桿行程)。 |
| `%APPDATA%\JoyGlide\helper_log.txt` | 與 `config.json` 放在同一個資料夾,可從系統匣選單「開啟記錄檔」開啟。超過 10 MB 會輪替為 `helper_log.old.txt`。啟動時自動建立,持續寫入所有重要事件(按鍵、HID 事件、OSK 偵測、狀態切換等)。 |
| `wmi_log.txt` | 記錄收到的 `AsusAtkWmiEvent` 診斷資訊,寫在程式的工作目錄。 |

---

## 疑難排解

### 效能監測與開發驗證

設定視窗的「即時監測」會每秒顯示 JoyGlide 占整台機器的 CPU 百分比，以及最近 512 輪輸入處理的平均、P99、最長耗時。處理耗時不包含輪詢等待，也不代表完整的手把到畫面延遲。另有輸入傳送失敗計數，可搭配日誌的 `[InputDelivery]` 訊息定位問題。

比較效能時，請在相同控制器與前景應用下，分別觀察閒置、持續推動右搖桿、開啟螢幕鍵盤、斷線後重連。控制器、休眠恢復與電力消耗仍需在實機驗證。

開發期間使用以下指令，避免建置自動終止正在使用的 JoyGlide：

```powershell
dotnet test Tests/JoyGlide.Tests.csproj -p:SkipKillJoyGlide=true
dotnet build JoyGlide.csproj -c Release -p:SkipKillJoyGlide=true -p:OutputPath=bin/Improved/
```

未連線的 XInput 插槽最多每 500 ms 探測一次；連線中的插槽維持每輪讀取。陀螺儀閒置時採 100 ms 回報，啟用瞄準時恢復快速回報，並遵守感測器最低間隔。磁碟日誌由容量有限的背景佇列處理，避免磁碟變慢時阻塞輸入。看門狗會回報超過 5 秒沒有進度的輪詢階段，並在原執行緒恢復後清除輸入狀態；它不會另外啟動一條與卡住執行緒競爭的輪詢。

| 現象 | 處理方式 |
|---|---|
| 系統匣圖示出現,但搖桿完全沒反應 | 確認控制器有被 Windows 辨識(Steam / `xinputtest` 都能測),並檢查系統匣「生效手把」是否勾選了該控制器。把滑鼠移到圖示上,若狀態是「暫停映射」,代表目前前景程式被判定為遊戲,見下面兩列。 |
| `Start+Back` 切換 Active 沒效果 | 檢查 `EnableStartBackToggle` 是否為 `true`;若啟用,Start/Back 同時按住期間不會送出各自原本的按鍵。Xbox 應用程式在前景時這個組合鍵不作用。 |
| 進入遊戲後搖桿被 JoyGlide 吃掉 | `Auto` 模式靠「無邊框且蓋滿螢幕的視窗」判斷遊戲,視窗化的遊戲不會被辨識。在 `AppSpecificModes` 把該遊戲的處理序指定為 `Gamepad`,或按住 `Start+Back` 手動暫停。 |
| 進遊戲後 JoyGlide 沒暫停 | 檢查遊戲的處理序名稱是否在 `FullscreenWhitelist` 中，或在 `AppSpecificModes` 中指定為 `Mouse`。 |
| `LB` 短按沒開啟快速鍵選單 | 確認 `ButtonMappings.LB.Action == "ShowQuickActions"`;按住超過 300 ms 會變成 Layer 2,放開時不會開選單。 |
| `Layer 2` 提示沒出現 | 確認 `EnableButtonMappings = true` 且有對應的 `Layer2Mappings` 設定;Layer 2 只在 `A/B/X/Y/RB/Start` 與十字鍵 8 個方向生效。 |
| 虛擬鍵盤打不開 | Windows 觸控鍵盤需要手動啟用一次(設定 → 個人化 → 工作列 → 觸控鍵盤)。JoyGlide 會優先用 `ITipInvocation`,失敗時自動 fallback 到 `TabTip.exe` / `osk.exe`。 |
| 校正搖桿後游標還是有飄移 | 校正時(執行「校正搖桿偏移」後 1.5 秒)請把搖桿完全放開,不要接觸;校正後的偏移值會寫回 `LStickDriftOffsetX/Y` 與 `RStickDriftOffsetX/Y`。 |
| 改 `config.json` 沒生效 | 確認改的是 `%APPDATA%\JoyGlide\config.json`(不是專案或執行檔旁的那份),且 JSON 沒有語法錯誤;解析失敗時 JoyGlide 會保留舊設定、跳出系統匣通知,並在 `helper_log.txt` 留下錯誤訊息。 |
| 不確定某個按鍵現在會做什麼 | 用 `ShowKeyOverview` 動作叫出「按鍵一覽」(範例設定:按住 `LB`、右搖桿「下→上」),會列出目前程式實際生效的全部對應。 |
| 某個程式裡十字鍵捲動太快 | 該程式可能把每個滾輪訊息都當成一整格。把它的處理序或群組名稱加進 `SmoothScrollExcludedProcesses`。 |
| 想要完全自訂的全域按鍵配置 | 把 `ButtonMappings` 內對應按鍵的 `Action` 改成 `None`,並在 `AppSpecificMappings` 為常用應用各自提供完整映射。 |

---

## 授權

本專案僅以「現況」提供,未附帶任何明示或暗示之擔保。請依各 ASUS 控制器驅動程式與 Windows 版本之授權條款使用。
