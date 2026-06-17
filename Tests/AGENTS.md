# JoyGlide 開發嚴格規則 (AGENTS.md)

以下規則在開發、修改設定檔、或新增按鍵映射時**必須嚴格遵守**，不得違反。

---

## 1. 右搖桿必須控制滑鼠指標

- 右搖桿 (`RStick`) 的行為**永遠且唯一**是控制滑鼠指標移動。
- `EnableRightStickMouse` 必須保持 `true`。
- 不得將右搖桿對應到方向鍵、捲動、或其他任何非滑鼠指標的行為。
- 右搖桿手勢 (`RightStickGestures`) 可用來觸發快捷鍵，但不可取代右搖桿本身的滑鼠指標功能。

## 2. RB 只能是滑鼠左鍵

- `RB` 按鍵的 `Action` **永遠且唯一**是 `MouseLeftClick`。
- 任何情況下（包含 Layer2、應用程式專用映射 `AppSpecificMappings`、`AppSpecificLayer2Mappings`、Game Mode）都不得將 RB 改為其他行為。
- RB 不得觸發鍵盤按鍵、組合鍵、或任何非滑鼠左鍵的動作。

## 3. RT 只能是滑鼠右鍵

- `RT` 按鍵的 `Action` **永遠且唯一**是 `MouseRightClick`。
- 任何情況下（包含 Layer2、應用程式專用映射、Game Mode）都不得將 RT 改為其他行為。
- RT 不得觸發鍵盤按鍵、組合鍵、或任何非滑鼠右鍵的動作。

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

## 6. 設定檔修改流程

- 程式執行時讀取的設定檔位於 `%AppData%\JoyGlide\config.json`（由 `Program.cs` 中的 `ConfigFilePath` 定義）。
- Git 追蹤的設定檔位於專案根目錄 `config.json`。
- **修改設定檔時的正確流程**：
  1. **先**修改 Git 追蹤的本機設定檔（專案根目錄的 `config.json`）。
  2. **再**將修改後的 `config.json` 複製到程式執行時讀取的位置（`%AppData%\JoyGlide\config.json`）。
- 不可反過來操作：不可直接修改 `%AppData%` 下的設定檔而不更新 Git 追蹤的版本，否則兩者會不一致且變更無法被版本控制追蹤。

## 7. 其他注意事項

- 修改 `config.json` 前必須確認上述規則未被破壞。
- 若需要對違反上述規則的現有設定進行修正，必須一併更新所有相關的應用程式專用映射。
- 新增應用程式專用映射時，必須檢查是否不小心覆蓋了全域跨應用程式按鍵。
