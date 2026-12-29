# アーキテクチャ設計 / Architecture Design

## MVVMパターンの実装

このプロジェクトは、Model-View-ViewModel (MVVM) パターンおよび単方向データフロー（`Game.Core → UiStateStore → Game.App`）を採用しています。

```
┌─────────────────────────────────────────────────────────────┐
│                      Game.App (UI Layer)                    │
│  ┌──────────────┐         ┌─────────────────────────────┐  │
│  │   Views      │◄────────┤   Panel ViewModels          │  │
│  │  (AXAML)     │         │  - MainMenu, PlayerInfo     │  │
│  │              │         │  - Combat, Shop, Base       │  │
│  │  MainWindow  │         │  - GameLog                  │  │
│  │  UiShellView │         └──────────────▲──────────────┘  │
│  └──────────────┘                        │ 購読             │
│                                  ┌───────┴───────┐         │
│                                  │  UiStateStore │         │
│                                  │  (UiState)    │         │
│                                  └───────▲───────┘         │
│                                          │ SyncUiState()   │
│                                  ┌───────┴───────────────┐ │
│                                  │  MainWindowViewModel  │ │
│                                  │  (IGameCommands)      │ │
│                                  └───────┬───────────────┘ │
└──────────────────────────────────────────┼─────────────────┘
                                           │ 参照 / 操作
                                           ▼
┌─────────────────────────────────────────────────────────────┐
│                   Game.Core (Logic Layer)                   │
│  ┌──────────────────────────────────────────────────────┐  │
│  │  GameEngine / GameSession / Party / Player / Enemy   │  │
│  │  States (InDungeon, InCombat, Shopping, Returning,   │  │
│  │          InBase)                                     │  │
│  │  Items / Shop / Crafting / Base / Save               │  │
│  └──────────────────────────────────────────────────────┘  │
└─────────────────────────────────────────────────────────────┘
```

## プロジェクト構成

### Game.Core（ゲームロジック層）
ビジネスロジックとゲームルールを含む独立したクラスライブラリ。

#### コアモデル / 進行
- **Player.cs**: 冒険者キャラクター
  - 6基礎能力値（`AdventurerStats`: STR/DEX/INT/SEN/END/WIL）、役職適性（`RoleAptitude`）、特性（`Traits`）、熟練度（`ProficiencyRecord`）
  - 装備スロット5枠（`Weapon`, `Armor`, `Shield`, `Legs`, `Accessory`）
  - 品質・強化段階・特化・6能力値ボーナス込みの実効能力値計算（`EffectiveStats`, `EffectiveAptitude`, `TotalStr`..`TotalWil`, `TotalMaxHp`, `TotalMaxMp`, `TotalAttack`, `TotalDefense`, `CarryCapacity`, `TotalHitBonus`, `TotalScoutRange`）
  - 消費アイテム使用・装備変更API（`UseItem`, `Equip`, `Unequip`）
- **Party.cs**: 遠征パーティ集約（最大4名、最小1名）
  - パーティ全体の状態集約（`IsAlive`, `ShouldRetreat`, `IsFullyHealed`, `NeedsRecovery`, `TotalGold`）
  - ゴールド消費（`SpendGold`）と編成操作（`AddMember`, `RemoveMember`, `SwapMember`）、品質付き戦利品付与（`AddLoot`）
- **Enemy.cs**: 敵キャラクター（スライム、ゴブリン、オーク、ドラゴン）
- **GameSession.cs**: セーブ対象の純粋なドメイン状態
  - `Party`, `ReserveMembers`, `CurrentFloor`, `RoomsExplored`, `CurrentEnemy`, `GameLog`
  - `SharedInventories`（`Stash` / `Loot`）、`CurrentShopStock`、`Facilities`、`AutoRelaunchInBase`
- **GameEngine.cs**: ゲーム進行・RNG・モード遷移・操作APIのオーケストレーション
  - 探索・戦闘・ショップ・帰還・拠点の各モード管理
  - アイテム使用/装備変更（`UsePotion`, `UseConsumable`, `EquipItem`, `UnequipItem`）
  - ショップ操作（`BuyShopItem`, `LeaveShop`）
  - 拠点準備（`CraftItem` / `TryCraftItem`（加工方針・担当者能力・素材品質対応）, `GetActiveBaseCrafter`, `EnhanceEquippedItem`, `EnhanceStashEquipment`, `HireMember`, `AssignRole`, `AddToParty`, `RemoveFromParty`, `SwapPartyMember`, `UpgradeFacility`, `SetAutoRelaunchInBase`, `LaunchExpedition`）
- **GameEnums.cs**: 列挙型定義（`GameState`, `DungeonRoom`, `CombatResult`）
- **XoshiroRng.cs**: スナップショット可能な決定的乱数生成器（xoshiro128**）

#### サブシステム
- **Adventurers/**: `AdventurerStats`, `AdventurerStatsFactory`, `AdventurerRole`, `RoleAptitude`, `TraitType`, `ITrait`, `TraitFactory`, `Traits/*`（11種）, `ProficiencyKind`, `ProficiencyRecord`
- **Items/**: `ItemRegistry`（デフォルト7種: 既存3種＋革の鎧・鉄の盾・韋駄天のブーツ・職人の護符）, `ItemDefinition`, `ItemInstance`（`UpgradeLevel`, `Quality`, `Specialization` 対応）, `ItemQuality` / `CraftingSpecialization` / `ItemQualityHelper`, `EquipmentSlot`（5スロット）, `EquipmentData`（6能力値・品質・特化補正）, `ConsumableData`, `HealEffect`（品質・濃縮特化対応）, `MaterialData`, `InventoryContainer`, `InventoryService`（品質別スタック・移送・消費対応）
- **Shop/**: `ShopStockItem`（ショップ部屋の商品・価格・在庫）
- **Crafting/**: `CraftingRecipe`, `CraftingIngredient`, `CraftingRegistry`（デフォルト6レシピ）, `CraftingPolicy` / `CraftingPolicyHelper`（`Standard` / `Careful` / `Hasty` / `Specialized`）, `CraftingCalculator` / `CraftingOutcome`
- **Base/**: `FacilityType`（`Infirmary`, `ScoutGuild`, `Armory`）, `BaseFacilities`（レベル・強化コスト・永続ボーナス）
- **States/**: `IGameMode`, `InDungeonMode`（宝箱品質抽選・5種装備ドロップ）, `InCombatMode`（敵/ボス品質抽選・5種装備ドロップ）, `ShoppingMode`, `ReturningMode`, `InBaseMode`, `IGameComponent`
- **Save/**: `GameSaveData`, `SessionStateData`（`InventoryEntryData` に `Quality`/`Specialization` 対応）, `PlayerData`（`EquippedItemData` に5スロット・`Quality`/`Specialization` 対応、レガシー互換）, `ModeStateData`（`ShoppingModeData` を含むポリモーフィックDTO）

### Game.App（UI層）
Avalonia UIを使用したプレゼンテーション層。

#### 状態管理
- **UiState.cs**: UI向け immutable record 群（`UiState`（`ActiveCrafterSummary`/`MaterialQualitySummary` 対応）, `PlayerSnapshot`（5スロット・`EffectiveStats` 対応）, `InventoryItemSnapshot`（品質/特化対応）, `ShopItemSnapshot`, `CraftingRecipeSnapshot`（方針別コスト再計算対応）, `FacilitySnapshot`）
- **IUiStateStore.cs / UiStateStore.cs**: 単一状態ストア（record equality で差分検知・通知）
- **IGameCommands.cs**: パネルから `MainWindowViewModel` へのコマンド境界（`CraftItem(recipeId, policy)` 対応）

#### ViewModels
- **MainWindowViewModel.cs**: メインウィンドウのビューモデル
  - `GameEngine` を Tick し、`SyncUiState()` で `UiStateStore` を更新
  - `IGameCommands` 実装（ゲーム開始、ポーション使用、装備変更、ショップ購入/離脱、方針指定加工/強化、雇用/役職任命/編成、施設強化、自動再遠征切替、再遠征開始）
- **UiShellViewModel.cs**: パネルレイアウト管理（Nav / Workspace / Bottom 3ゾーン）

#### Panels
- **PanelViewModelBase.cs**: パネル VM 基底クラス（`UiStateStore` 購読・自動破棄）
- **8 パネル VM**: `MainMenu`, `PlayerInfo`, `Automation`, `Expedition`, `Combat`, `Shop`, `Base`, `GameLog`
  - Nav: `PlayerInfo`, `Automation`
  - Workspace: `MainMenu`, `Expedition`, `Combat`, `Shop`, `Base`
  - Bottom: `GameLog`
  - 各パネルは `OnStateChanged(UiState)` で可視性・表示内容・操作可否を更新

#### Views
- **MainWindow.axaml / UiShellView.axaml**: 3ゾーンレイアウトのシェル
- **ShopPanel.axaml**: ショップ商品一覧・購入・離脱 UI（コンパイル済みバインディング `x:DataType` 対応）
- **BasePanel.axaml**: 回復状況・ポーション使用・5スロット装備変更・加工担当者/素材品質内訳/加工方針選択付きアイテム加工・強化・雇用/役職任命/編成・施設強化 UI

## データフロー

```
User Input (Button Click)
    ↓
View (*.axaml, compiled bindings)
    ↓
Command Binding (Row/Panel RelayCommand → IGameCommands)
    ↓
MainWindowViewModel → GameEngine method / Tick()
    ↓
SyncUiState() → UiStateStore.Update(UiState)
    ↓  (record equality で差分検知)
PanelViewModelBase.OnStateChanged(UiState)
    ↓
Observable Property / ObservableCollection Changed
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

- **.NET 8** (Core / App / Core.Tests), **.NET 10** (App.Tests)
- **C# 12**
- **Avalonia UI 11.3** (Compiled Bindings Enabled)
- **CommunityToolkit.Mvvm**
- **xUnit**

## 設計原則

1. **関心の分離**: ロジックとUIを完全に分離
2. **単方向データフロー**: `Game.Core → UiStateStore → Game.App`
3. **依存性の逆転**: UIがロジックに依存、逆はない
4. **テスタビリティ**: ロジック層・UI状態投影層を独立してテスト可能
5. **拡張性**: アイテム・レシピ・施設・モードを容易に追加可能
