# JoyGlide 開發嚴格規則 (AGENTS.md)

以下規則在開發、修改設定檔、或新增按鍵映射時**必須嚴格遵守**，不得違反。

---

## 1. 右搖桿必須控制滑鼠指標

- 右搖桿 (`RStick`) 的行為**永遠且唯一**是控制滑鼠指標移動。
- `EnableRightStickMouse` 必須保持 `true`。
- 不得將右搖桿對應到方向鍵、捲動、或其他任何非滑鼠指標的行為。
- 右搖桿手勢 (`RightStickGestures`) 可用來觸發快捷鍵。**唯一例外**：在第 2 層（Layer 2）啟用且手勢功能開啟時，右搖桿會轉譯為手勢輸入，在此情況下會暫時停止控制滑鼠指標移動以利手勢操作，此設計不視為取代或違反此規則。`EnableShortcutWheel = true` 時同理：第 2 層期間右搖桿改為選擇快捷輪的方向（取代右搖桿手勢），放開 LB 立刻恢復為滑鼠指標。


## 2. RB 只能是滑鼠左鍵

- `RB` 按鍵的 `Action` **永遠且唯一**是 `MouseLeftClick`。
- **唯一例外**：此規則不適用於第2層按鍵（例如 `Layer2Mappings`、`AppSpecificLayer2Mappings`）。在此例外下，第2層的 RB 可以改為其他行為（如開啟自製螢幕小鍵盤）。
- 在第1層（包含第1層的應用程式專用映射 `AppSpecificMappings`、Game Mode）中，RB 依然不得改為其他行為，也不得觸發鍵盤按鍵、組合鍵、或任何非滑鼠左鍵的動作。

## 3. RT 只能是滑鼠右鍵

- `RT` 按鍵的 `Action` **永遠且唯一**是 `MouseRightClick`。
- 任何情況下（包含 Layer2、應用程式專用映射、Game Mode）都不得將 RT 改為其他行為。
- RT 不得觸發鍵盤按鍵、組合鍵、或任何非滑鼠右鍵的動作。
- **例外一（OSK）**：當螢幕鍵盤（OSK）可見且 `EnableOskRtSwitchInputMethod = true` 時，按下 RT 會在 RT「按下」那一刻週期切換輸入法（呼叫 `ActivateKeyboardLayout(HKL_NEXT)` 並合成 `Win+Space`），並**不會**執行滑鼠右鍵。此例外**僅**在 OSK 可見時生效；OSK 一旦關閉，RT 立刻恢復為滑鼠右鍵。實作於 `Program.ProcessButtonState` 的 OSK 攔截與 `Program.SwitchInputMethod`。
- **例外二（字母輪）**：當 `EnableLetterWheel = true`、按住 LB 且左搖桿已推出（字母輪已顯示）時，RT 作為字母輪的大寫切換，**不會**執行滑鼠右鍵；進入字母輪當下若 RT 正按著，會先放開滑鼠右鍵。此例外**僅**在字母輪顯示期間生效：左搖桿推出之前，按住 LB 時的 RT 仍是滑鼠右鍵；放開 LB 後 RT 恢復為滑鼠右鍵（若 RT 當時仍按著，需放開再按才會送出右鍵，避免誤觸）。實作於 `Program.LetterWheel.cs` 與 `Program.ProcessButtons`。
- 除上述兩個例外，`Layer2Mappings` / `AppSpecificLayer2Mappings` 仍不得定義 RT（`MappingPolicy.Enforce` 會在載入時移除）。這條限制沿用自最初的規則，當時並未記錄具體理由；若日後要開放，需一併修改 `MappingPolicy`。

## 4. 對稱規則

- 所有按鍵設定必須盡可能滿足**左右對稱**。
- 對稱原則：
  - 若某個功能對應到右側按鍵（如 `DPadRight`、`DPadRightUp`、`DPadRightDown`、`RStick` 手勢），則其**反向/對稱功能**必須對應到左側對應按鍵。
  - 若某個功能對應到上方按鍵（如 `DPadUp`、`DPadLeftUp`、`DPadRightUp`），則其**反向功能**必須對應到下方對應按鍵。
- 具體範例：
  - 若 `DPadRight`（或 Layer2 下的 `DPadRight`）對應 `Alt+Tab`（切換到下一個視窗），則 `DPadLeft` 必須對應 `Alt+Shift+Tab`（切換到上一個視窗）。
  - 若 `DPadRightUp` 對應 `Ctrl+Tab`（下一個分頁），則 `DPadLeftUp` 必須對應 `Ctrl+Shift+Tab`（上一個分頁）。
  - 若 `DPadUp` 對應音量增加，則 `DPadDown` 必須對應音量減少。
  - `RB` / `RT` 的對稱：RB 為左鍵，RT 為右鍵（已固定，參見規則 2、3）。
  - `LB` / `LT` 若有功能指派，也需滿足對稱（如 LB 為 Layer2 切換，則 LT 應避免干擾此對稱性）。

## 5. 跨應用程式按鍵必須全域一致

- 任何會產生**跨應用程式效果**的按鍵組合，其手把對應必須是**全域定義**，且**不得**在任何應用程式專用映射中被覆蓋或客製化。
- 跨應用程式效果的定義：該按鍵組合的執行結果會影響**當前應用程式以外的視窗或系統狀態**。例如：
  - `Alt+Tab`（切換視窗）
  - `Alt+Shift+Tab`（反向切換視窗）
  - `Win+Tab`（工作檢視）
  - `Ctrl+Win+Left/Right`（切換虛擬桌面）
  - 系統音量控制
  - 媒體播放控制
- 具體規則：
  - 若全域 `Layer2Mappings` 中 `DPadRight` 定義為 `Alt+Tab`，則**任何** `AppSpecificLayer2Mappings` 中都**不得**重新定義 `DPadRight`。
  - 換言之：只要某個手把按鍵組合在全域層級已被指派為跨應用程式快捷鍵，該組合在所有應用程式專用設定中都必須保持不變（要麼不定義、要麼定義為完全相同）。
  - 應用程式專用映射只能覆蓋**僅在該應用程式內有意義**的按鍵（如瀏覽器內的分頁切換可因瀏覽器而異，但若該分頁切換快捷鍵本身是跨應用程式通用的 `Ctrl+Tab`，則也建議全域定義）。

## 6. 其他注意事項

- 修改 `config.json` 前必須確認上述規則未被破壞。
- 若需要對違反上述規則的現有設定進行修正，必須一併更新所有相關的應用程式專用映射。
- 新增應用程式專用映射時，必須檢查是否不小心覆蓋了全域跨應用程式按鍵。
- **Pro Controller 可以操控螢幕鍵盤（OSK）**。螢幕鍵盤（`osk.exe` / `TabTip` / `TextInputHost`）**並未**將自己暴露為 XInput / GameController 目標，因此 Switch Pro Controller（以及其他原生 XInput 控制器）**無法**直接以「手把」身分操作 OSK——OSK 上沒有可由手把推動的虛擬游標，使用者**不能**用搖桿把焦點移到某個按鍵上後再按 A 確認。**不要**嘗試新增「原生手把 OSK 模式」之類的功能：它**無法**運作，OSK 會直接忽略手把輸入。
  - JoyGlide 採用「OSK 開啟時保持控制器轉譯」的方式讓 Pro Controller 可以操作 OSK：右搖桿推動滑鼠游標在 OSK 按鍵上移動、RB 點擊按鍵、ABXY 送出 `Enter`/`Esc`/`Backspace`/`Space`（與一般全域映射相同），所有按鍵仍然各自執行其在 `ButtonMappings` 中的設定，**不**會被切到 Gamepad 模式。
  - 唯一的例外是 RT（見 §3）：在 OSK 可見時 RT 會切換輸入法而非送出滑鼠右鍵，因為對 OSK 而言滑鼠右鍵沒有意義。
  - 設定細節：`EnableOskRtSwitchInputMethod`（預設 `true`）位於「進階」分頁，使用者可以關閉以讓 RT 在 OSK 期間仍送出滑鼠右鍵。OSK 偵測見 `Program.IsTouchKeyboardVisible()`。
- **字母輪（`EnableLetterWheel`）**：按住 LB 並推左搖桿後，`Y`/`X`/`B`/`A` 輸入該方向的字，`RB` 切到數字與符號頁，`RT` 切到大寫頁，直到放開 LB。
  - RB 在此屬於規則 2 的第 2 層例外；左搖桿推出去之前，第 2 層的 RB 仍是 `Layer2Mappings` 的設定。
  - RT 在此屬於規則 3 的例外二；**右搖桿不得被字母輪佔用**（規則 1），LT 也維持原本的功能。
  - 字母輪啟用時左搖桿手勢停用；右搖桿不受字母輪影響。
- **快捷輪（`EnableShortcutWheel`）**：按住 LB 並推右搖桿後，畫面顯示 8 個方向各最多 8 個快捷鍵，以**十字鍵**（上／左／右／下與四個斜向）執行該方向對應位置的那一個；有斜向格子的那一格在放開十字鍵時才執行，避免斜按時先接通的那個方向誤觸，直到放開 LB。選擇鍵用十字鍵而不是 `Y`/`X`/`B`/`A`，因為右手拇指在右搖桿上。
  - 右搖桿在此屬於規則 1 的第 2 層例外；右搖桿推出去之前，第 2 層的十字鍵仍是 `Layer2Mappings` 的設定（`Alt+Tab` 等）。推出去之後十字鍵歸快捷輪使用，搖桿回到中心也一樣，直到放開 LB。
  - 快捷輪顯示期間按住 `RB` 切到第 2 頁（功能鍵等），屬於規則 2 的第 2 層例外；右搖桿推出去之前，第 2 層的 RB 仍是 `Layer2Mappings` 的設定。快捷輪**不得使用 RT**（規則 3），也不佔用 `Y`/`X`/`B`/`A`。
  - 快捷輪啟用時右搖桿手勢停用。字母輪與快捷輪同一時間只會出現一個：先推的那支搖桿為準，直到放開 LB。
  - 版面在 `config.json` 的 `ShortcutWheel`（全域）與 `AppSpecificShortcutWheel`（依程式覆寫），鍵名為「方向:十字鍵」，例如 `Right:Up`，斜向為 `UpLeft`、`UpRight`、`DownLeft`、`DownRight`，例如 `UpLeft:DownRight`；第 2 頁加上 `RB+` 前綴，例如 `RB+Up:Left`。每一格（一個方向的快捷鍵）只放同一個主題，標題寫在 `ShortcutWheelTitles` / `AppSpecificShortcutWheelTitles`；程式專用的覆寫應維持該格的主題，只把按鍵換成該程式裡對應的那一個。格子分成固定與依程式變化兩種：`AppSpecificShortcutWheel` 只能覆寫依程式變化的格子，即第 1 頁的 `Up`（分頁／視窗）、`Right`（瀏覽／窗格）、`Down`（檔案／指令）、`UpRight`／`DownLeft`／`DownRight`（全域留白，給程式專用，例如終端機的 tmux 指令與剪貼）與第 2 頁的 `RB+Down`（文字）、`RB+DownRight`（其他）；其餘格子（檢視、游標、程式、功能鍵、按鍵、移動、自訂方向鍵）在每個程式都相同，不得覆寫，沒有例外。游標的動作全部集中在 `UpLeft` 一格：十字鍵斜按到哪個角，游標就到螢幕的那個角（`UpLeft:UpLeft` 等），「游標置中」在 `UpLeft:Up`。同一個概念在每個程式都放在同一格的同一個位置，例如「上一個字／下一個字」一律是 `RB+Down:Left`／`RB+Down:Right`（`ShortcutWheelTests` 會檢查）。十字鍵方向要和動作的含義一致（左＝上一個／行首，右＝下一個／行尾，上＝開啟／放大／往上，下＝關閉／縮小／往下）。同一個程式裡，快捷輪的格子不得與 Layer 2 按鍵或其他格子送出相同的按鍵（`MappingAudit` 與測試會檢查）；例如終端機的 `Alt+Q` 已在 `LB`+`X`，就不再放進快捷輪。同一格內左右、上下須成對（規則 4）；跨應用程式快捷鍵不得放在 `AppSpecificShortcutWheel`（規則 5，`MappingPolicy.Enforce` 會移除）。實作於 `Program.ShortcutWheel.cs`。
  - 版面定義在 `Logic/LetterWheel.cs`，成對符號須維持左右對稱（規則 4）。實作於 `Program.LetterWheel.cs`。
