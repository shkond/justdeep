# アーキテクチャ設計 / Architecture Design

## MVVMパターンの実装

このプロジェクトは、Model-View-ViewModel (MVVM) パターンと単一UI状態ストア (`UiStateStore`) を採用しています。

```
┌──────────────────────────────────────────────────────────────────────┐
│                         Game.App (UI Layer)                          │
│  ┌────────────────────┐      ┌────────────────────────────────────┐  │
│  │ Views (AXAML)      │◄─────┤ ViewModels / Panels                │  │
│  │ - MainWindow       │      │ - MainWindowViewModel (IGameCommands)│ │
│  │ - UiShellView      │      │ - UiShellViewModel                 │  │
│  │ - PlayerInfoPanel  │      │ - PanelViewModelBase + 6 Panel VMs │  │
│  │ - AutomationPanel  │      │ - UiState / UiStateStore           │  │
│  │ - MainMenuPanel    │      └──────────────────┬─────────────────┘  │
│  │ - CombatPanel      │                         │                    │
│  │ - BasePanel        │      ┌──────────────────┴─────────────────┐  │
│  │ - GameLogPanel     │      │ Services                           │  │
│  └────────────────────┘      │ - JsonFileSaveStorage (ISaveStorage)│ │
│                              └──────────────────┬─────────────────┘  │
└─────────────────────────────────────────────────┼────────────────────┘
                                                  │ 参照
                                                  ▼
┌──────────────────────────────────────────────────────────────────────┐
│                       Game.Core (Logic Layer)                        │
│  - GameEngine      : 進行ループ・モード遷移・自動化判定・セーブ統合   │
│  - GameSession     : パーティ・階層・敵・共有インベントリ・ログ集約   │
│  - Party / Player  : パーティ管理・ステータス・装備・個人インベントリ │
│  - Enemy           : 敵キャラクター定義とスケーリング                 │
│  - XoshiroRng      : xoshiro128** 再現可能乱数生成器                  │
│  - States/         : IGameMode / IGameComponent と各モード実装        │
│  - Items/          : アイテム定義・レジストリ・効果・インベントリ操作 │
│  - Save/           : シリアライズDTO群・ISaveStorage                  │
└──────────────────────────────────────────────────────────────────────┘
```

## プロジェクト構成

### Game.Core（ゲームロジック層）
I/O や UI に依存しない独立したクラスライブラリ。

#### ルート
- **GameEngine.cs**: ゲーム進行エンジン（旧 `GameManager` を置換）
  - `StartNewGame`, `Tick`, `TransitionTo`, `LaunchExpedition`, `UsePotion`
  - 自動化ルール保持 (`AutomationStateData`) と判定 (`ShouldRetreat`, `SetRetreatHpThreshold`, `SetAutoReturnEnabled`, `SetAutoReexpeditionEnabled`, `UpdateAutomation`)
  - 任意の `ISaveStorage` を受け取り、拠点到着時のオートセーブおよび手動 `SaveGame` / `LoadGame` / `HasSaveData` を提供
  - `CreateSaveData` / `LoadSaveData` による DTO スナップショット変換（Seed・RNG状態・モード状態・自動化設定を含む）
- **GameSession.cs**: ドメインデータ集約（セーブ対象）
  - `Party`, `CurrentFloor`, `RoomsExplored`, `CurrentEnemy`, `GameLog`, `CurrentStateId`, `SharedInventories`（`Stash` / `Loot`）
  - `ToSnapshot` / `FromSnapshot`
- **Party.cs**: パーティ管理
  - メンバー一覧、生存判定、`ShouldRetreat` / `ShouldRetreatAt`、回復/戦闘対象選択、経験値・ゴールド分配
- **Player.cs**: プレイヤーキャラクター
  - ステータス（HP、攻撃力、防御力、レベル、経験値、ゴールド、所持重量上限 `CarryCapacity`）
  - 装備スロット (`EquipmentSlot`)・ボーナス計算・消耗品使用 (`UseItem`)
  - `ShouldRetreatAt(double hpThresholdRatio)` / `ShouldRetreat`
  - 個人インベントリ (`PersonalInventory`)
- **Enemy.cs**: 敵キャラクター（スライム、ゴブリン、オーク、ドラゴン）とセーブ変換
- **XoshiroRng.cs**: Seed 初期化および内部状態スナップショット対応の `xoshiro128**` PRNG
- **GameEnums.cs**: `GameState`, `DungeonRoom`, `CombatResult`

#### States/
- **IGameMode.cs**: 排他ゲームモード契約
- **IGameComponent.cs**: 並列ゲームコンポーネント契約（将来拡張用）
- **InDungeonMode.cs**: 自動部屋探索（敵・ボス・宝箱・ショップ・空部屋）と `engine.ShouldRetreat()` 撤退判定
- **InCombatMode.cs**: 自動ターン戦闘、敵撃破時の報酬・階層進行、戦闘中・勝利後の `engine.ShouldRetreat()` 撤退判定、戦闘中の敵復元対応
- **ReturningMode.cs**: 階層深度に応じた帰還カウントダウンと拠点遷移
- **InBaseMode.cs**: 拠点での HP 回復、`AutoReexpeditionEnabled` に応じた自動/手動再遠征

#### Items/
- **ItemRegistry.cs / ItemDefinition.cs / ItemInstance.cs / ItemCategory.cs**: アイテム定義・登録・インスタンス管理
- **EquipmentData.cs / EquipmentSlot.cs**: 装備データとスロット定義
- **ConsumableData.cs / IItemEffect.cs / HealEffect.cs**: 消耗品と効果システム
- **MaterialData.cs**: 素材データ定義
- **InventoryContainer.cs / InventoryEntry.cs / InventoryKind.cs / InventoryRules.cs / InventoryService.cs / TransferResult.cs**: 重量制限・スタック統合・コンテナ間移動（`Personal` / `Stash` / `Loot`）

#### Save/
- **GameSaveData.cs**: トップレベル保存 DTO（フォーマットバージョン、Seed、RNG状態、セッション、モード、コンポーネント、自動化設定）
- **SessionStateData.cs / PlayerData.cs**: セッション・プレイヤー・インベントリのシリアライズ DTO
- **ModeStateData.cs**: `System.Text.Json` ポリモーフィック DTO（`InDungeon` / `InCombat` / `Returning` / `InBase`、`EnemySaveData`）
- **ComponentData.cs**: 並列コンポーネント用基底 DTO（派生実装時にポリモーフィック属性を追加）
- **AutomationStateData.cs**: 自動化ルール設定 DTO（`RetreatHpThreshold`, `AutoReturnEnabled`, `AutoReexpeditionEnabled`, `TaskQueue`）
- **ISaveStorage.cs**: 永続化抽象インターフェース（`Save`, `Load`, `Exists`）

### Game.App（UI層）
Avalonia UI を使用したプレゼンテーション層。

#### Services
- **JsonFileSaveStorage.cs**: `ISaveStorage` の JSON ファイル実装（一時ファイル経由のアトミック書き込みと `Exists()` 判定）

#### 状態管理・基盤
- **UiState.cs**: UI向け immutable record（`PlayerSnapshot`、階層・敵・ログ、自動化設定、`HasSaveData`）
- **IUiStateStore.cs / UiStateStore.cs**: 単一状態ストア（record equality で差分検知・通知）
- **IGameCommands.cs**: パネル向けコマンド契約（`StartGame`, `UsePotion`, `LaunchExpedition`, `SaveGame`, `LoadGame`, `SetRetreatHpThreshold`, `SetAutoReturnEnabled`, `SetAutoReexpeditionEnabled`）
- **ViewLocator.cs**: Panel VM / ViewModel から対応する AXAML View を解決
- **BoolToChevronConverter.cs**: Bottom ログ領域の開閉ボタン表示変換

#### ViewModels
- **MainWindowViewModel.cs**: メインウィンドウ VM
  - `GameEngine`（`JsonFileSaveStorage` 接続）と `DispatcherTimer`（~60fps）を保持
  - `IGameCommands` 実装、`HasSaveData` のメモリ管理（60fps ループ内でのディスク I/O 回避）、`SyncUiState()` によるストア更新
- **UiShellViewModel.cs**: 3ゾーンレイアウト管理（`Nav` / `Workspace` / 折りたたみ可能な `Bottom`）

#### Panels（6 パネル VM + Views）
- **PanelViewModelBase.cs / IPanelViewModel.cs**: `UiStateStore` 購読・破棄を行うパネル基底クラス
- **Nav スロット**
  - **PlayerInfoPanelViewModel.cs / PlayerInfoPanel.axaml**: プレイヤー情報・現在地表示
  - **AutomationPanelViewModel.cs / AutomationPanel.axaml**: 自動帰還 ON/OFF、撤退 HP しきい値スライダー、自動再遠征 ON/OFF（ストア同期ガード付き）
- **Workspace スロット**
  - **MainMenuPanelViewModel.cs / MainMenuPanel.axaml**: 新規ゲーム開始・続きから（ロード）
  - **CombatPanelViewModel.cs / CombatPanel.axaml**: 敵情報表示
  - **BasePanelViewModel.cs / BasePanel.axaml**: HP 回復進捗、再遠征、手動セーブ・ロード
- **Bottom スロット**
  - **GameLogPanelViewModel.cs / GameLogPanel.axaml**: ゲームログ（最新15件）

#### Views
- **MainWindow.axaml**: ルートウィンドウ（`UiShellView` を配置）
- **Panels/Views/UiShellView.axaml**: 3ゾーン（Nav / Workspace / Bottom）レイアウト定義

## データフロー

```
User Input (Button / CheckBox / Slider)
    ↓
Panel View (AXAML)
    ↓
RelayCommand / Property Change → IGameCommands
    ↓
MainWindowViewModel → GameEngine (Action / Automation / Save / Load / Tick)
    ↓  (拠点到着時は ISaveStorage 経由でオートセーブ)
SyncUiState() → UiStateStore.Update(UiState)
    ↓  (record equality で差分検知)
PanelViewModelBase.OnStateChanged(UiState)
    ↓
Observable Property Changed
    ↓
View Update (UI Refresh)
```

## 依存関係

```
Game.App
  └─► Game.Core

Game.Core.Tests
  └─► Game.Core

Game.App.Tests
  ├─► Game.App
  └─► Game.Core
```

## 技術スタック

- **.NET 8** (`Game.Core`, `Game.App`, `Game.Core.Tests`) / **.NET 10** (`Game.App.Tests`)
- **C# 12**
- **Avalonia UI 11.3.24**（クロスプラットフォーム UI フレームワーク）
- **CommunityToolkit.Mvvm**（MVVM 実装支援）
- **System.Text.Json**（ポリモーフィック JSON シリアライズ）
- **xUnit**（ユニットテストフレームワーク）

## 設計原則

1. **関心の分離**: ロジック・永続化抽象 (`Game.Core`) と UI・ファイル I/O (`Game.App`) を分離
2. **単一責任の原則**: 各モード・サービス・パネル VM が明確な責務を持つ
3. **依存性の逆転**: UI および具象ストレージが `Game.Core` のインターフェースに依存
4. **決定性と再現性**: `XoshiroRng` の Seed・状態をセーブデータに含め、ロード後も同じ進行を再現可能
5. **テスタビリティ**: ロジック層・ストア層・パネル VM 層をそれぞれ独立してユニットテスト可能

## 今後の拡張予定（Phase 1 以降）

- アイテム・装備・インベントリの UI 接続と探索イベントでのドロップ実装
- 複数メンバーのパーティ編成・雇用・役割管理 UI
- 並列コンポーネント (`IGameComponent`) によるバフ/デバフ・状態異常
- ショップ・素材加工・クラフトシステム
- 継承システム（死亡・引退時の能力引き継ぎ）と不死化
- タスクキュー (`AutomationStateData.TaskQueue`) のスケジューラ実装
