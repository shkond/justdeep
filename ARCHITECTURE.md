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
- **AdventurerTrait.cs**: 冒険者特性（`Vanguard`, `Guardian`, `Vitality`, `Seeker`）と決定的な名前ハッシュ割当（`AdventurerTraitHelper`、FNV-1a 32-bit）
- **Player.cs**: 冒険者キャラクター
  - 基本ステータス（HP、攻撃力、防御力、レベル、経験値、ゴールド、所持重量、`CombatProficiency`、`Trait`）
  - 装備スロット（`Weapon`, `Armor`, `Accessory`）と強化段階・呪いの指輪込みの補正計算（`TotalAttack`, `TotalDefense`, `TotalMaxHp`, `EffectiveProficiency`, `ProficiencyAttackBonus`, `ExpGainBonusPercent`）
  - 呪い固着判定（`IsSlotCurseBound`, `CursedRecoveryPenalty`, `CursedCombatRecoil`）
  - 消費アイテム使用・装備変更API（`UseItem`, `CanEquip`, `Equip`, `Unequip(slot, force)`）
- **Party.cs**: 遠征パーティ集約（最大4名、最小1名）
  - パーティ全体の状態集約（`IsAlive`, `ShouldRetreat`, `ShouldRetreatAt`, `IsFullyHealed`, `NeedsRecovery`, `TotalGold`）
  - ゴールド消費（`SpendGold`）と編成操作（`AddMember`, `RemoveMember`, `SwapMember`）
- **Enemy.cs**: 敵キャラクター（スライム、ゴブリン、オーク、ドラゴン）
- **GameSession.cs**: セーブ対象の純粋なドメイン状態
  - `Party`, `ReserveMembers`, `CurrentFloor`, `RoomsExplored`, `ExpeditionCount`, `LastSettlementSummary`, `CurrentEnemy`, `GameLog`
  - `SharedInventories`（`Stash` / `Loot`）、`CurrentShopStock`、`Facilities`、`AutoRelaunchInBase`
- **GameEngine.cs**: ゲーム進行・RNG・モード遷移・操作APIのオーケストレーション
  - 探索・戦闘・ショップ・帰還・拠点の各モード管理
  - アイテム使用/装備変更/解呪（`UsePotion`, `UseConsumable`, `EquipItem`, `EquipItemInstance`, `UnequipItem`, `PurifyCursedRing`）
  - ショップ操作（`BuyShopItem`, `LeaveShop`）
  - 拠点準備・世代交代（`CraftItem`, `EnhanceEquippedItem`, `EnhanceStashEquipment`, `HireMember`, `AddToParty`, `RemoveFromParty`, `SwapPartyMember`, `RetireAdventurer`, `HandleAdventurerDeathInCombat`, `UpgradeFacility`, `SetAutoRelaunchInBase`, `LaunchExpedition`, `RequestRetreat`）
  - 自動化・セーブ/ロード（`ShouldRetreat`, `UpdateAutomation`, `SaveGame`, `LoadGame`, `CreateSaveData`, `LoadSaveData`）
- **GameEnums.cs**: 列挙型定義（`GameState`, `DungeonRoom`, `CombatResult`）
- **XoshiroRng.cs**: スナップショット可能な決定的乱数生成器（xoshiro128**）

#### サブシステム
- **Items/**: `ItemRegistry`（`cursed_ring` を `BasePrice: 0` で登録）, `ItemDefinition`, `ItemInstance`（`InstanceId`, `UpgradeLevel`, `CursedRing` 対応）, `CursedRingData` / `CursedRingFactory`, `EquipmentData`, `ConsumableData`, `HealEffect`, `MaterialData`, `InventoryContainer`, `InventoryService`（`FindInstanceById` / `TryTakeInstanceById` 対応）
- **Shop/**: `ShopStockItem`（ショップ部屋の商品・価格・在庫）
- **Crafting/**: `CraftingRecipe`, `CraftingIngredient`, `CraftingRegistry`（鉄の剣の鍛造・回復ポーション調合）
- **Base/**: `FacilityType`（`Infirmary`, `ScoutGuild`, `Armory`）, `BaseFacilities`（レベル・強化コスト・永続ボーナス）
- **States/**: `IGameMode`, `InDungeonMode`, `InCombatMode`（熟練度攻撃補正・呪い反動・戦死時指輪生成・勝利時熟練度獲得）, `ShoppingMode`, `ReturningMode`, `InBaseMode`（呪い回復低下）, `IGameComponent`
- **Save/**: `GameSaveData`（FormatVersion 2）, `SessionStateData`（`InventoryEntryData.InstanceId`/`CursedRing`）, `PlayerData`（`CombatProficiency`, `Trait`, `EquippedItemData.InstanceId`/`CursedRing`）, `CursedRingSaveData`, `AutomationStateData`, `ModeStateData`（ポリモーフィックDTO）

### Game.App（UI層）
Avalonia UIを使用したプレゼンテーション層。

#### 状態管理
- **UiState.cs**: UI向け immutable record 群（`UiState`, `PlayerSnapshot`, `InventoryItemSnapshot`, `ShopItemSnapshot`, `CraftingRecipeSnapshot`, `FacilitySnapshot` — 特性・熟練度・指輪詳細・固着/解呪コスト対応）
- **IUiStateStore.cs / UiStateStore.cs**: 単一状態ストア（record equality で差分検知・通知）
- **UiStateProjection.cs**: `GameEngine` から `UiState` への投影（呪いの指輪を個体別に展開）
- **IGameCommands.cs**: パネルから `MainWindowViewModel` へのコマンド境界（`EquipItemInstance`, `PurifyCursedRing`, `RetireAdventurer` を含む）

#### ViewModels
- **MainWindowViewModel.cs**: メインウィンドウのビューモデル
  - `GameEngine` を Tick し、`SyncUiState()` で `UiStateStore` を更新
  - `IGameCommands` 実装（開始、ポーション、装備/個体装備/解呪、ショップ、加工/強化、雇用/編成/引退、施設強化、自動化ルール、手動セーブ/ロード）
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
- **BasePanel.axaml**: 回復状況・ポーション使用・装備変更（武器/防具/装飾品・解呪・呪いの指輪継承詳細）・アイテム加工/強化・雇用/編成/引退（指輪生成）・施設強化・手動セーブ/ロード UI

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
