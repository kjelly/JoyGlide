# JoyGlide

> 一個常駐於系統匣的 Windows 工具，把 **ROG Ally / ROG Ally X** 的 XInput 控制器變成鍵盤與滑鼠,讓你用搖桿操作桌面與應用程式。

`JoyGlide` 讀取 XInput 控制器,並透過 `SendInput` 把虛擬鍵盤/滑鼠事件送回 Windows。預設設定就能應付「用手把瀏覽網頁、滑鼠瀏覽桌面、進入遊戲時自動暫停並把手把訊號原封不動交還給遊戲」的需求。

---

## 目錄

- [特色](#特色)
- [系統需求](#系統需求)
- [快速開始](#快速開始)
- [編譯](#編譯)
- [執行與操作](#執行與操作)
- [設定檔 `config.json`](#設定檔-configjson)
  - [頂層切換與模式](#頂層切換與模式)
  - [左搖桿 (方向鍵) 行為](#左搖桿-方向鍵-行為)
  - [右搖桿 (滑鼠) 行為](#右搖桿-滑鼠-行為)
  - [Trigger 行為](#trigger-行為)
  - [按鍵映射 `ButtonMappings`](#按鍵映射-buttonmappings)
  - [應用程式專用映射](#應用程式專用映射)
  - [Layer 2 (`LB` 長按)](#layer-2-lb-長按)
  - [快速鍵選單 `QuickActions`](#快速鍵選單-quickactions)
  - [全螢幕白名單與應用專用模式](#全螢幕白名單與應用專用模式)
  - [Game Mode 組合鍵](#game-mode-組合鍵)
  - [硬體按鈕 (Library / Command Center)](#硬體按鈕-library--command-center)
- [動作類型 (`ButtonAction.Action`)](#動作類型-buttonactionaction)
- [按鍵名稱](#按鍵名稱)
- [輔助模組與檔案](#輔助模組與檔案)
- [疑難排解](#疑難排解)

---

## 特色

- **左搖桿 → 方向鍵 (或 WASD)**:具備角度磁吸、滯後 (hysteresis)、軸鎖、動態重複延遲,終端機中還會自動切換到更嚴格的 Strict Mode。
- **右搖桿 → 滑鼠游標**:支援橢圓形死區、動態平滑、振幅依賴加速度、雙搖桿方向加成/精準、LT/RT 動態速度切換、邊緣加速、慣性滑行等。
- **按鍵完整重映射**:每個按鈕都能映射成按鍵、組合鍵、滑鼠點擊/滾輪、開啟虛擬鍵盤、執行程式等;支援 **雙擊** 觸發第二動作。
- **Layer 2 (`LB` 長按)**:按住 `LB` 時 `A/B/X/Y/D-Pad` 切換到第二組映射,常用於 Ctrl+C / Ctrl+V / 方向跳字等編輯動作。
- **快速鍵選單 (`LB` 短按)**:在桌面中央彈出可鍵盤導向的選單,內含虛擬鍵盤、剪貼簿、截圖、Emoji 等預設動作。
- **與 GHelper 自動協調**:`Auto` 模式下會讀取 GHelper 設定,當 GHelper 偵測到遊戲時自動暫停映射,把控制器原封不動交還給遊戲。
- **全螢幕偵測**:`Mouse`/`Auto` 模式下若前景為全螢幕,自動暫停映射,避免干擾遊戲。
- **應用程式專用設定**:可為 Chrome / Firefox / Windows Terminal / Tabby / Wave 等不同前景應用設定不同的按鍵組合,並提供「開新分頁」「上一頁」等預設。
- **熱重載**:執行中編輯 `config.json` 會自動被偵測並重新載入,不必重啟。
- **系統匣 UI**:右鍵選單可切換方向鍵 / WASD、重新載入設定、用 Notepad 開啟設定、結束程式。
- **單一實例**:啟動時會自動終止舊的執行個體,避免重複佔用。

---

## 系統需求

- **作業系統**:Windows 10 / 11 (x64)。
- **執行階段**:[.NET 9.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (含 Windows Desktop)。
- **硬體**:任一 XInput 相容控制器。預設設定與隱藏功能是為了 **ASUS ROG Ally (`PID 0x1ABE`) 與 ROG Ally X (`PID 0x1B4C`)** 設計;但所有按鍵/搖桿邏輯透過 `xinput1_4.dll` 取得,任何 XInput 控制器都能用。
- **可選**:
  - [GHelper](https://github.com/seerge/g-helper):若要讓 `Auto` 模式在啟動遊戲時自動暫停映射,並讓 JoyGlide 能切換 Ally 的硬體 Gamepad/Desktop 模式,建議安裝。
  - Windows 觸控鍵盤:提供 `ShowOSK` 動作所需的 `TabTip.exe` / `IPTip_Main_Window`。

> JoyGlide 啟動時會測試自己是不是 Ally/Ally X(透過 `HidSharp` 列舉 ASUS HID 裝置);若不是,它仍會用 XInput 提供所有按鍵/搖桿功能,只是不會主動切換 Ally 硬體模式。

---

## 快速開始

1. 下載或編譯出 `JoyGlide.exe`。
2. 把整個輸出資料夾(包含 `JoyGlide.exe`、`JoyGlide.dll`、`config.json` 與相依 DLL)放在任意目錄。
3. 雙擊 `JoyGlide.exe` 啟動 — 不會跳出主視窗,只會在系統匣出現圖示。
4. 按住搖桿開始操作。

> 第一次啟動若 `config.json` 不存在,程式會寫入一組預設設定(包含大量註解式的中文 `Label` 方便閱讀)。

---

## 編譯

```bash
# 需求: .NET 9 SDK
cd <repo-root>          # 也就是包含 JoyGlide.csproj 的那個目錄
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained false
```

可執行檔會在 `bin/Release/net9.0-windows/win-x64/publish/`(或 `bin/Release/net9.0-windows/`)。

主要 NuGet 相依套件(已記錄在 `JoyGlide.csproj`):

| 套件 | 用途 |
|---|---|
| `HidSharp 2.6.4` | 列舉 ASUS Ally HID 介面,讀取 Library/Command Center 按鍵事件 |
| `System.Management 10.0.8` | 訂閱 `AsusAtkWmiEvent` WMI 事件(目前僅作診斷 log) |

---

## 執行與操作

啟動後只有一個 **系統匣圖示**。把滑鼠移過去會看到以下提示:

```
Stick Snap Helper
模式: 自動 (Auto)        ← 模式: 自動 / 滑鼠 / 手把
狀態: 映射中 (Active)    ← 狀態: 映射中 / 暫停映射 / 手動暫停
前景: chrome             ← 當前前景處理序
```

圖示中央字母代表目前的 `BaseMode`:

| 字母 | 顏色 | 意義 |
|---|---|---|
| `A` (自動) | 藍/灰 | 自動根據遊戲/全螢幕決定是否暫停 |
| `M` (滑鼠) | 藍/灰 | 永遠嘗試套用鍵盤/滑鼠映射 |
| `G` (手把) | 藍/灰 | 完全不套用映射,把控制器原封不動傳給遊戲 |

圖示為藍色代表 `Active`(正在套用映射),灰色代表 `Suspended`(暫停中)。

### 系統匣右鍵選單

- **按壓鍵: ArrowKeys / WASD** — 一鍵切換左搖桿方向鍵是 `↑↓←→` 還是 `WASD`。
- **重載設定檔** — 手動重新讀取 `config.json`(程式本身每圈 poll 也會自動偵測檔案變更)。
- **編輯設定檔** — 用 Notepad 開啟 `config.json`。
- **開啟記錄檔** — 用 Notepad 開啟 `%APPDATA%\JoyGlide\helper_log.txt`。
- **結束程式** — 釋放所有按鍵,卸載鉤子,離開。

### 搖桿快捷手勢

| 操作 | 效果 |
|---|---|
| `Start + Back` 同時按住 0.8 秒 | 切換 Active ↔ 手動暫停(`EnableStartBackToggle` 啟用時),會發出 800/1200 Hz 嗶聲。 |
| `LB` 短按 (< 400 ms) | 開啟「快速鍵選單」中央彈窗(↑↓ 選擇、A/Enter 確認、B/Esc 取消)。 |
| `LB` 長按 (≥ 400 ms) | 進入 Layer 2,`A/B/X/Y/D-Pad` 切換到 `Layer2Mappings`;同時 `Layer2HintOverlay` 在螢幕底部中央顯示目前 Layer 2 對應的快捷鍵。 |
| `L3` (左搖桿下按) | 預設觸發 `ShowOSK`(虛擬鍵盤)。 |
| `R3` (右搖桿下按) | 預設觸發 `MouseMiddleClick`。 |

---

## 設定檔 `config.json`

設定檔位於執行檔相同目錄。執行期間修改並儲存,程式會在下一次輪詢(≤ 10 ms)自動重新載入;若 JSON 解析失敗,則保留原本已載入的設定。

> 任何缺失的欄位都會落入 `AppConfig.cs` 中的預設值 — 你只需要覆寫想調整的部分。

### 頂層切換與模式

| 欄位 | 型別 | 預設 | 說明 |
|---|---|---|---|
| `BaseMode` | `"Mouse" \| "Gamepad" \| "Auto"` | `"Auto"` | 主要工作模式。透過系統匣右鍵可以切換 `KeyMode`,但 `BaseMode` 是直接編輯 `config.json` 後由「重載設定檔」套用。 |
| `KeyMode` | `"ArrowKeys" \| "WASD"` | `"ArrowKeys"` | 左搖桿映射成 `↑↓←→` 或 `WASD`。可從系統匣選單切換。 |
| `ControlHardwareMode` | bool | `true` | 是否主動把 ROG Ally 切到 Gamepad(1) / Desktop(3) 硬體模式;當虛擬鍵盤或受控應用(如 `tabtip`)前景時強制回 Gamepad,避免硬體搖桿直接被吃掉。 |
| `EnableStartBackToggle` | bool | `false` | 啟用 `Start+Back` 0.8 秒長按切換 Active/手動暫停。 |
| `ShowStatusToast` | bool | `true` | 映射暫停、恢復或切到僅游標模式時，在螢幕上方短暫顯示提示（例如進入遊戲時顯示「映射已暫停」）。提示不會搶走焦點，也不會擋住點擊。 |
| `EnableLeftStickMapping` | bool | `true` | 關閉後左搖桿不再送出方向鍵。 |
| `EnableRightStickMouse` | bool | `true` | 關閉後右搖桿不再移動滑鼠。 |
| `EnableButtonMappings` | bool | `true` | 關閉後所有按鍵映射失效,僅保留 `ShowQuickActions` 永遠可用。 |
| `AutoSuspendWithGHelper` | bool | `true` | `Auto` 模式下,當 GHelper 顯示為 `controller_mode = 2` 且目前實體模式為 `1` (Gamepad) 時,自動暫停映射。 |
| `Deadzone` | int (0–32767) | `8000` | 左搖桿/右搖桿的圓形死區半徑(XInput 座標尺度)。 |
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
| `EnableTerminalStrictMode` | `true` | 終端機中改用更嚴格的閾值。 |
| `TerminalStartAngleThresholdDegrees` | `15` | 終端機專用 `StartAngleThresholdDegrees`。 |
| `TerminalKeepAngleThresholdDegrees` | `45` | 終端機專用 `KeepAngleThresholdDegrees`。 |
| `TerminalRepeatDelayMinMs` / `TerminalRepeatDelayMaxMs` | `300` / `400` | 終端機專用動態重複延遲。 |
| `TerminalRepeatIntervalMinMs` / `TerminalRepeatIntervalMaxMs` | `120` / `400` | 終端機專用動態重複間隔。 |
| `TerminalProcesses` | (見下) | 觸發終端機 Strict Mode 的處理序名稱(小寫、不含副檔名)。 |
| `LStickDriftOffsetX` / `LStickDriftOffsetY` | `0` | 漂移補償,從原始 XInput 座標扣掉該值再做正規化。建議用「校正搖桿偏移」自動取得。 |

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
| `EnablePiecewiseMouseCurve` | `false` | **已被 `MouseCurveMode = "Piecewise"` 取代，保留是為了不破壊舊 config**。`MouseCurveMode` 優先。 |
| `PiecewiseMouseThreshold` / `PiecewiseMouseLowSpeedMax` | `0.60` / `0.30` | 兩段曲線的門檻與低速段最大速度比例(僅在 `MouseCurveMode = "Piecewise"` 時使用)。 |
| `EnableAmplitudeDependentAcceleration` | `true` | 加速度乘以「推桿深度超出門檻」的比例,深推才會吃到完整加速。 |
| `MouseAccelerationMagnitudeThreshold` | `0.50` | 上述門檻。 |
| `AutoDetectMouseYAxisRatio` | `true` | 自動用主螢幕解析度計算 Y 軸比例。 |
| `EnableEllipticalDeadzone` | `true` | 死區形狀:啟用 = 對角線距離,較寬容;關閉 = 圓形,較嚴格。 |
| `RStickDeadzoneX` / `RStickDeadzoneY` | `0` | 橢圓死區的 X / Y 半徑;`0` 時沿用 `Deadzone`。 |
| `EnableMouseInertia` | `false` | 放開搖桿後是否慣性滑行一段距離。 |
| `MouseInertiaDeceleration` | `300` | 慣性減速度(像素/秒²)。 |
| `MouseInertiaThreshold` | `5` | 慣性啟動的最低瞬時速度。 |
| `EnableDualStickPrecision` | `true` | 左搖桿也推出去時,滑鼠速度按比例下降(用左搖桿瞄準)。 |
| `DualStickPrecisionReductionLimit` | `0.70` | 最大可降低 70%。 |
| `EnableDualStickDirectionalSpeed` | `true` | 同向推雙搖桿時加速,反向推時減速(用於賽車等)。 |
| `DualStickSameDirectionBoostLimit` / `DualStickOppositeDirectionReductionLimit` | `0.50` / `0.70` | 同向加成 / 反向減速上限。 |
| `EnableLtFrequencyScaling` | `true` | 按住 LT 時搖桿/按鍵的重複頻率也跟著 LT 深度變化(深按更慢,適合精準瞄準)。 |
| `LtFrequencyBoostLimit` | `0.80` | LT 滿壓時重複頻率最多 ×(1 - 0.80) = 0.20。 |
| `EnableLtMouseSpeedTransition` | `false` | 按住 LT 時滑鼠速度由 `LtMouseDecelFactor` 線性變到 `LtMouseAccelFactor`。 |
| `LtMouseDecelFactor` / `LtMouseAccelFactor` | `1.00` / `2.00` | 上述速度過渡的起點/終點乘數。 |
| `EnableLtSmoothingControl` | `true` | 按住 LT 時平滑係數逐漸變小到 `LtExtremeSmoothingTarget`(深按 → 極致平滑)。 |
| `LtExtremeSmoothingTarget` | `0.03` | LT 滿壓時的目標平滑係數。 |
| `EnableRtMouseSpeedTransition` | `true` | 按住 RT 時滑鼠速度由 `RtMouseDecelFactor` 線性變到 `RtMouseAccelFactor`(預設用於「壓住右鍵拖曳時變精準」)。 |
| `RtMouseDecelFactor` / `RtMouseAccelFactor` | `0.25` / `1.00` | 上述速度過渡的起點/終點乘數。 |
| `MouseEdgeBoostThreshold` | `0.95` | 推桿深度超過 95% 時觸發「邊緣加速」。 |
| `MouseEdgeBoostMultiplier` | `1.5` | 邊緣加速乘數。 |
| `AppSpecificMouseSpeed` | `{}` | 給特定處理序覆寫 `MouseSpeed`,例如 `{"chrome": 12, "firefox": 12}`。 |
| `RStickDriftOffsetX` / `RStickDriftOffsetY` | `0` | 右搖桿漂移補償(可透過「校正搖桿偏移」自動填入)。 |

### Trigger 行為

| 欄位 | 預設 | 說明 |
|---|---|---|
| `TriggerLightThreshold` | `30` | 觸發 `LT` / `RT` 動作的最小按壓深度(0–255)。 |
| `TriggerHardThreshold` | `180` | 觸發 `LT_Hard` / `RT_Hard` 動作的最小按壓深度;`LT` / `LT_Hard` 並非互斥,過門檻會同時觸發。 |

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

預設提供的全域映射(`ButtonMappings`)摘錄:

| 按鍵 | 動作 | Label |
|---|---|---|
| `Start` | `KeyPress(Enter)` | Enter |
| `Back` | `ComboPress(Win+Space)` | 切換語言 (Win+Space) |
| `A` | `KeyPress(Enter)` + 雙擊 `ShowOSK` | Enter / 螢幕鍵盤 |
| `B` | `KeyPress(Esc)` | Escape |
| `X` | `KeyPress(Backspace)` | Backspace |
| `Y` | `KeyPress(Space)` + 雙擊 `Tab` | Space / Tab |
| `LB` | `ShowQuickActions` | 快速鍵選單 (按住切換 Layer 2) |
| `LT` | `None` | (無動作;LT 深度仍會驅動「頻率/平滑度/速度過渡」三組獨立開關) |
| `RB` | `MouseLeftClick` | Mouse L-Click |
| `RT` | `MouseRightClick` | Mouse R-Click |
| `DPad*` | 滑鼠滾輪 4 向（平滑捲動，見下） | Scroll Up/Down/Left/Right |
| `LStickClick` | `ShowOSK` | Virtual Keyboard |
| `RStickClick` | `MouseMiddleClick` | Mouse M-Click |
| `LT_Hard` | `None`(保留為佔位按鍵,可改派其他動作) | — |

### 應用程式專用映射

`AppSpecificMappings` 是 `處理序名稱 → 按鍵 → 動作` 的雙層字典。當前景處理序名稱(小寫、不含副檔名)命中時,該處理序指定的按鍵會 **完全覆寫** 全域設定,直到焦點離開。

```json
"AppSpecificMappings": {
  "chrome": {
    "DPadLeftUp":   { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "W"], "Label": "關閉分頁 (Ctrl+W)" },
    "DPadLeftDown": { "Action": "ComboPress", "VirtualKeys": ["Alt",  "Left"] },
    "DPadRightUp":  { "Action": "ComboPress", "VirtualKeys": ["Ctrl", "T"] },
    "DPadRightDown":{ "Action": "ComboPress", "VirtualKeys": ["Alt",  "Right"] }
  },
  "firefox": { /* 同上,示範用完全相同的瀏覽器快捷鍵 */ }
}
```

預設只包含 `chrome` 與 `firefox` 的方向鍵 4 角快捷鍵(關分頁、開分頁、上/下一頁)。

> 範例:在 Chrome 中,推 DPad 到左上(`DPadLeftUp`)就會送出 `Ctrl+W`,但其他按鍵仍走全域 `ButtonMappings`。

### Layer 2 (`LB` 長按)

當 `LB` 被按住(且過程中沒有觸發其他按鍵)時,`A/B/X/Y/D-Pad*` 切換到 `Layer2Mappings`,顯示 `Layer2HintOverlay` 提示目前對應的快捷鍵。鬆開 `LB` 立即還原。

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

`AppSpecificLayer2Mappings` 與 `AppSpecificMappings` 用法相同 — 為不同終端/瀏覽器提供 Layer 2 專用快捷鍵。預設包含:

- `tabby` / `wave` / `windowsterminal`:命令列專用(`A` 送出 Enter、`B` 中斷執行、`X` EOF、`Y` 貼上、D-Pad 跳字 / 歷史)。
- `chrome` / `firefox`:在 Layer 2 中改用 `Ctrl+V/Esc/Ctrl+X/Ctrl+C` 與分頁切換(`Ctrl+Shift+Tab` / `Ctrl+Tab`)。

> 終端機專用 Layer 2 會與終端機 Strict Mode 一起使用,確保切換方向時不會誤觸。

### 快速鍵選單 `QuickActions`

`LB` 短按會開啟中央彈窗,內含 `QuickActions` 陣列(預設 21 項，涵蓋虛擬鍵盤、剪貼簿、截圖、語音輸入、視窗靠左/靠右、顯示桌面、切換視窗、工作管理員、鎖定電腦等)。可用方向鍵選擇、`A/Enter` 確認、`B/Esc` 取消。UI 一次最多顯示 16 項，超過不會隨畫面滾動，請依使用頻率調整陣列順序。

`AppSpecificQuickActions` 可以為特定應用提供另一組選單(預設為空)。

預設包含的特殊動作(由 `ExecuteButtonAction` 處理):

| `Action` | 效果 |
|---|---|
| `ShowQuickActions` | 開啟快速鍵選單(永遠啟用,即使在 Gamepad 模式)。 |
| `ShowOSK` | 透過 `ITipInvocation` COM 或 `TabTip.exe` / `osk.exe` 切換觸控虛擬鍵盤。 |
| `RunProcess` | 啟動 `Path` 指定的執行檔,並傳入 `Arguments`。 |
| `CalibrateStick` | 開始 1.5 秒的搖桿漂移校正,自動寫回 `RStickDriftOffsetX/Y` 與 `LStickDriftOffsetX/Y`。 |
| `ShowKeyOverview` | 顯示「按鍵一覽」：目前前景程式實際生效的全部對應（按鍵、十字鍵、按住 LB 的第 2 層、搖桿手勢），程式或群組專用的對應以橘色標示。再按一次關閉，切換到其他程式或 20 秒後自動關閉；畫面不搶焦點、不擋點擊。 |
| `CursorToWindowCenter` | 把游標直接移到目前視窗（在螢幕上可見部分）的中央；沒有視窗時移到螢幕中央。 |
| `CursorToTopLeft` / `CursorToTop` / `CursorToTopRight` / `CursorToLeft` / `CursorToCenter` / `CursorToRight` / `CursorToBottomLeft` / `CursorToBottom` / `CursorToBottomRight` | 把螢幕分成 3×3 九宮格，游標直接跳到該格的中央。多螢幕時以目前視窗所在的螢幕為準。 |

游標跳躍動作沒有預設綁定。用途是長距離移動時先跳到大致位置，再用右搖桿微調；可以綁在 Layer 2 按鍵、搖桿手勢（例如右搖桿多段手勢「上→左」對應 `CursorToTopLeft`）或快速鍵選單。

### 全螢幕白名單與應用專用模式

| 欄位 | 說明 |
|---|---|
| `FullscreenWhitelist` | 全螢幕時仍套用鍵鼠映射的處理序清單，預設為 `chrome`、`firefox`、`chatgpt`。 |
| `AppSpecificModes` | 以小寫處理序名稱（不含 `.exe`）指定 `Mouse` / `Gamepad` / `Auto`，覆寫 `BaseMode`。 |

手動暫停優先。螢幕鍵盤可見時，JoyGlide 會保持鍵鼠轉譯，即使前景是遊戲或設定為 `Gamepad`。關閉鍵盤後，依應用程式設定及全域模式恢復操作。`Mouse` 強制開啟映射，`Gamepad` 暫停一般映射。`Auto` 在桌面遇到無標題列且覆蓋整個螢幕的視窗時暫停，白名單、桌面系統程序及已有專用設定的程式除外。

### ROG Xbox Ally X 開機進入 Xbox 模式

1. 確認 Windows「設定 → 應用程式 → 啟動」已有 JoyGlide。若沒有，把正式版 `JoyGlide.exe` 的捷徑放進 `shell:startup`。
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
| `LongPressLibraryAction` | `ButtonAction` | Library 按住 ≥ 800 ms 觸發。預設 `KeyPress(Win)` 開啟開始功能表。 |
| `LongPressControlCenterAction` | `ButtonAction` | Command Center 按住 ≥ 800 ms 觸發。預設 `KeyPress(Win)`。 |

識別步驟:

1. 把 `LibraryButtonVK` 與 `CommandCenterButtonVK` 留為 0,啟動 JoyGlide。
2. 開啟 `helper_log.txt`,按一下兩個按鍵,找到 `VK=0xXX` 的特殊/媒體鍵值。預設只記錄掃描碼為 0 的合成按鍵（ASUS 驅動送出的就是這種）；實體鍵盤的 Shift/Ctrl/Alt 與標點只在 `EnableVerboseLogging = true` 時才會記錄。
3. 填回 `config.json`,`LongPressLibraryAction` / `LongPressControlCenterAction` 就能攔截長按。

> 短按(< 800 ms)會被 JoyGlide 忽略(讓 Windows / ASUS 該開什麼就開什麼);長按才會執行自訂動作。

---

## 動作類型 (`ButtonAction.Action`)

| `Action` | 必要欄位 | 行為 |
|---|---|---|
| `None` | — | 不做任何事(用於佔位或「把按鍵交還給遊戲」)。 |
| `KeyPress` | `VirtualKey` | 按住/放開單一按鍵。`Turbo=true` 時自動重複。 |
| `ComboPress` | `VirtualKeys[]` | 按住/放開一組按鍵;按下從左到右、放開從右到左。 |
| `MouseLeftClick` / `MouseRightClick` / `MouseMiddleClick` | — | 滑鼠三鍵 down/up。 |
| `MouseScrollUp` / `MouseScrollDown` | — | 按住時持續滾輪(垂直)。 |
| `MouseScrollLeft` / `MouseScrollRight` | — | 按住時持續滾輪(水平,使用 `MOUSEEVENTF_HWHEEL`)。 |
| `ShowQuickActions` | — | 開啟快速鍵選單 overlay。 |
| `ShowOSK` | — | 切換觸控虛擬鍵盤。 |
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
| `Program.Config.cs` | 預設設定、合併與遷移、`config.json` / `config.learned.json` 讀寫、搖桿校準器。 |
| `Program.Buttons.cs` | 按鍵處理、Layer 2、Game Mode 組合鍵、`ExecuteButtonAction`、釋放所有按鍵。 |
| `Program.KeyParsing.cs` | 把設定檔中的按鍵名稱解析成虛擬鍵碼。 |
| `Program.LeftStick.cs` | 左搖桿方向鍵與磁吸。 |
| `Program.RightStick.cs` | 右搖桿滑鼠、陀螺儀滑鼠、LT/RT 速度係數。 |
| `Program.Gestures.cs` | Layer 2 搖桿手勢辨識。 |
| `Program.Overlays.cs` | Layer 2 提示、快速鍵選單、自製鍵盤的顯示與輸入。 |
| `Program.Foreground.cs` | 前景視窗與程序判斷、全螢幕偵測、模式決定。 |
| `Program.Osk.cs` | 螢幕鍵盤偵測、游標減速、輸入法切換。 |
| `Program.Asus.cs` | GHelper 狀態、ASUS WMI 事件與 HID 監聽。 |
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
| `PInvoke/XInputNative.cs` | `XInputGetState` 與 `XINPUT_STATE` / `XINPUT_GAMEPAD` 結構。 |
| `PInvoke/InputSimulator.cs` | 透過 `SendInput` 送出鍵盤/滑鼠事件。 |
| `PInvoke/TipInvocation.cs` | 呼叫 Windows 內建的 `ITipInvocation` COM 介面切換觸控鍵盤。 |
| `Hardware/AsusHardwareController.cs` | 透過 `HidSharp` 把 Ally 切到 Gamepad(1) / Desktop(3) 硬體模式。 |
| `UI/TrayApplicationContext.cs` | 系統匣圖示、右鍵選單、托盤提示文字、動態圖示。 |
| `UI/QuickActionOverlay.cs` | `LB` 短按叫出的中央快速鍵選單。 |
| `UI/Layer2HintOverlay.cs` | `LB` 長按時底部中央顯示的 Layer 2 提示列。 |
| `%APPDATA%\JoyGlide\helper_log.txt` | 與 `config.json` 放在同一個資料夾,可從系統匣選單「開啟記錄檔」開啟。超過 10 MB 會輪替為 `helper_log.old.txt`。啟動時自動建立,持續寫入所有重要事件(按鍵、HID 事件、OSK 偵測、狀態切換等)。 |
| `wmi_log.txt` | 記錄收到的 `AsusAtkWmiEvent` 診斷資訊。 |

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
| 系統匣圖示出現,但搖桿完全沒反應 | 確認 XInput 控制器有被 Windows 辨識(Steam / `xinputtest` 都能測)。JoyGlide 只會取第一個連線中的 XInput 裝置 (index 0–3)。 |
| `Start+Back` 切換 Active 沒效果 | 檢查 `EnableStartBackToggle` 是否為 `true`;若啟用,Start/Back 在切換期間不會送出原本的 `Enter` / `Win+Space`。 |
| 進入遊戲後搖桿被 JoyGlide 吃掉 | 確認 `BaseMode = Auto` 且 `AutoSuspendWithGHelper = true`,並安裝 GHelper。或在遊戲中將 `BaseMode` 改為 `Gamepad`。 |
| 進遊戲後 JoyGlide 沒暫停 | 檢查遊戲的處理序名稱是否在 `FullscreenWhitelist` 中，或在 `AppSpecificModes` 中指定為 `Mouse`。 |
| `LB` 短按沒開啟快速鍵選單 | 確認 `ButtonMappings.LB.Action == "ShowQuickActions"`;若被改為長按 Layer 2,請檢查按鍵時間是否 < 400 ms。 |
| `Layer 2` 提示沒出現 | 確認 `EnableButtonMappings = true` 且有對應的 `Layer2Mappings` 設定;Layer 2 只在 `A/B/X/Y/D-Pad` 八個鍵生效。 |
| 虛擬鍵盤打不開 | Windows 觸控鍵盤需要手動啟用一次(設定 → 個人化 → 工作列 → 觸控鍵盤)。JoyGlide 會優先用 `ITipInvocation`,失敗時自動 fallback 到 `TabTip.exe` / `osk.exe`。 |
| 校正搖桿後游標還是有飄移 | 校正時(執行「校正搖桿偏移」後 1.5 秒)請把搖桿完全放開,不要接觸;校正後的偏移值會寫回 `LStickDriftOffsetX/Y` 與 `RStickDriftOffsetX/Y`。 |
| 改 `config.json` 沒生效 | 確認 JSON 沒有語法錯誤(用任何 JSON 線上工具驗證);JoyGlide 解析失敗時會保留舊設定,並在 `helper_log.txt` 留下錯誤訊息。 |
| 想要完全自訂的全域按鍵配置 | 把 `ButtonMappings` 內對應按鍵的 `Action` 改成 `None`,並在 `AppSpecificMappings` 為常用應用各自提供完整映射。 |

---

## 授權

本專案僅以「現況」提供,未附帶任何明示或暗示之擔保。請依各 ASUS 控制器驅動程式與 Windows 版本之授權條款使用。
