# アーキテクチャ設計 / Architecture Design

## MVVMパターンの実装

このプロジェクトは、Model-View-ViewModel (MVVM) パターンおよび単方向データフロー（`Game.Core → UiStateStore → Game.App`）を採用しています。

```
┌─────────────────────────────────────────────────────────────┐
│                      Game.App (UI Layer)                    │
│  ┌──────────────┐         ┌─────────────────────────────┐  │
│  │   Views      │◄────────┤   Panel ViewModels          │  │
│  │  (AXAML)     │         │  - MainMenu, PlayerInfo     │  │
│  │              │         │  - Automation, Expedition   │  │
│  │  MainWindow  │         │  - Combat, Shop, Base       │  │
│  │  UiShellView │         │  - GameLog                  │  │
│  └──────────────┘         └──────────────▲──────────────┘  │
│                                          │ 購読             │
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
│  │  GameEngine (partial) / GameSession / Party / Player │  │
│  │  Enemy / XoshiroRng                                  │  │
│  │  States (InDungeon, InCombat, Shopping, Returning,   │  │
│  │          InBase)                                     │  │
│  │  Items / Shop / Crafting / Base / Save               │  │
│  │  Dungeon / Automation / Immortality                  │  │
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
  - 装備スロット（`Weapon`, `Armor`, `Accessory`）と強化段階・品質（`ItemQuality`）・特化補正（`EquipmentBonusData`）・呪いの指輪込みの補正計算（`TotalAttack`, `TotalDefense`, `TotalMaxHp`, `EffectiveProficiency`, `ProficiencyAttackBonus`, `ExpGainBonusPercent`）
  - `ShouldRetreatAt` は `TotalMaxHp` 基準で判定（`HpPercent` / 自動回復 / 不滅の加護と統一）
  - 装備置換時の `CurrentHp` クランプ、レベルアップ時の `PersonalInventory.Rules.MaxWeight` 同期（`CarryCapacity` +5 と一致）
  - 呪い固着判定（`IsSlotCurseBound`, `CursedRecoveryPenalty`, `CursedCombatRecoil`）
  - 不死化状態（`IsImmortal`, `ImmortalReviveAvailable`, `TryImmortalRevive`）
  - 消費アイテム使用・装備変更API（`UseItem`, `CanEquip`, `Equip`, `Unequip(slot, force)`）
- **Party.cs**: 遠征パーティ集約（最大4名、最小1名）
  - パーティ全体の状態集約（`IsAlive`, `ShouldRetreat`, `ShouldRetreatAt`, `IsFullyHealed`, `NeedsRecovery`, `TotalGold`）
  - ゴールド消費（`SpendGold`）・編成操作（`AddMember`, `RemoveMember`, `SwapMember`）・戦利品配分（`AddLoot`、`ItemQuality` 対応）
- **Enemy.cs**: 敵キャラクター（`EnemyTableRegistry` と連携した階層帯別生成・16階〜エンドレス倍率スケーリング）
- **GameSession.cs**: セーブ対象の純粋なドメイン状態
  - `Party`, `ReserveMembers`, `CurrentFloor`, `DeepestFloorReached`, `SelectedStartFloor`, `RoomsExplored`, `ExpeditionCount`, `LastSettlementSummary`, `CurrentEnemy`, `GameLog`, `RecordFloorReached`
  - `SharedInventories`（`Stash` / `Loot`）、`CurrentShopStock`、`Facilities`、`AutoRelaunchInBase`、`SelectedCraftingPolicy`, `SelectedCraftingSpecialization`
- **GameEngine（責務別 `partial class` 分割）**:
  - **GameEngine.cs**: コア進行・RNG・モード遷移・自動化設定API（`ShouldRetreat`, `GetAutoRetreatReason`, `Set*`, `UpdateAutomation`, `RequestRetreat`）・施設強化・精算・出発階層・遠征開始（`UpgradeFacility`, `SetAutoRelaunchInBase`, `SettleExpeditionLoot`, `GetUnlockedStartFloors`, `SetStartFloor`, `ApplyBaseAutomationRules`, `LaunchExpedition`）
  - **GameEngine.Items.cs**: アイテム使用・装備/個体装備・解呪・ショップ操作（`UsePotion`, `UseConsumable`, `EquipItem`, `EquipItemInstance`, `UnequipItem`, `PurifyCursedRing`, `BuyShopItem`, `LeaveShop`）。購入直後に `ShoppingMode.SyncSnapshot` を同期
  - **GameEngine.Crafting.cs**: 拠点加工・装備強化・品質順素材消費（`GetAvailableBaseItemCount`, `SetCraftingPolicy`, `GetCraftingGoldCost`, `GetEnhancementGoldCost`, `CraftItem`, `EnhanceEquippedItem`, `EnhanceStashEquipment`）
  - **GameEngine.Roster.cs**: 雇用・編成・引退・戦死/継承・不死化（`HireMember`, `AddToParty`, `RemoveFromParty`, `SwapPartyMember`, `RetireAdventurer`, `HandleAdventurerDeathInCombat`, `GetImmortalityEvaluation`, `EvaluateImmortality`, `PerformImmortalityRitual`）。待機移動・交代時は装備を維持したまま個人所持品を倉庫へ返却
  - **GameEngine.SaveLoad.cs**: 永続化・スナップショット・モード復元（`HasSaveData`, `SaveGame`, `LoadGame`, `CreateSaveData`, `LoadSaveData`）。セーブ直前の `ShoppingMode` 在庫同期、`InBaseMode` の回復/待機フラグ復元に対応
- **GameEnums.cs**: 列挙型定義（`GameState`, `DungeonRoom`（`Event` 含む）, `DungeonEventType`（`HealingSpring`, `Trap`, `MiningPoint`）, `CombatResult`）
- **XoshiroRng.cs**: スナップショット可能な決定的乱数生成器（xoshiro128**）

#### サブシステム
- **Items/**: `ItemRegistry`（`cursed_ring` を `BasePrice: 0` で登録）, `ItemDefinition`, `ItemInstance`（`InstanceId`, `UpgradeLevel`, `Quality`, `SpecializationBonus`, `CursedRing`）, `ItemQuality` / `ItemQualityHelper`（階層・ボス補正の決定論的抽選・仮倍率）, `EquipmentBonusData`, `CursedRingData` / `CursedRingFactory`, `EquipmentData`, `ConsumableData`, `HealEffect`, `MaterialData`, `InventoryContainer`, `InventoryRules`（`MaxWeight` の internal 更新）, `InventoryService`（品質別スタック管理・`FindInstanceById` / `TryTakeInstanceById` 対応）
- **Shop/**: `ShopStockItem`（ショップ部屋の商品・価格・在庫）
- **Crafting/**: `CraftingRecipe`, `CraftingIngredient`, `CraftingRegistry`（鉄の剣の鍛造・回復ポーション調合）, `CraftingPolicy` / `CraftingSpecialization` / `CraftingPolicyHelper`, `CraftingBalance` / `CraftingCalculator`（方針別費用・平均品質継承・鍛錬場Lv補正・特化ボーナス）
- **Base/**: `FacilityType`（`Infirmary`, `ScoutGuild`, `Armory`）, `BaseFacilities`（レベル・強化コスト・回復/探索/戦闘/加工品質ボーナス）
- **Dungeon/**: `EnemyTable.cs`（`EnemyArchetype`, `FloorEnemyTier`, `EnemyTableRegistry`: 浅層1〜5 / 中層6〜10 / 深層11+・16階〜エンドレス倍率）, `DungeonEventResolver.cs`（癒やしの泉 / 罠 / 素材採掘ポイント）, `DungeonProgression.cs`（5階ごとのチェックポイント解放・検証・正規化）
- **Automation/**: `AutomationSettings.cs`（遠征/拠点ルールの設定・正規化・旧セーブ互換DTO変換）, `AutomationRuleEvaluator.cs`（RNG非消費・優先度付き評価: 遠征=自動回復→品質フィルタ→撤退［HP＞目標階層＞満杯］、拠点=自動売却→自動補充/安全積載→出発階層自動選択→再遠征判定）
- **Immortality/**: `ImmortalityRules.cs`（RNG非消費の複合条件判定・儀式コスト・回復半減/追加反動定数、詳細は `docs/IMMORTALITY_DESIGN.md`）
- **States/**: `IGameMode`, `InDungeonMode`（自動化ルール・イベント部屋・品質付き宝箱）, `InCombatMode`（自動回復・熟練度攻撃補正・呪い反動［不死+1］・不滅の加護発動・戦死/魂の消滅・目標階層到達判定）, `ShoppingMode`（在庫スナップショット保持・自動通過）, `ReturningMode`, `InBaseMode`（自動売却/補充/出発階層選択・不死/呪いの回復ペナルティ・補充完了待ち・`IsFullyRecovered`/`LoggedStandby` 保存）, `IGameComponent`
- **Save/**: `GameSaveData`（FormatVersion 2）, `SessionStateData`（`DeepestFloorReached`, `SelectedStartFloor`, `SelectedCraftingPolicy`, `SelectedCraftingSpecialization`, `InventoryEntryData.InstanceId`/`Quality`/`SpecializationBonus`/`CursedRing`）, `PlayerData`（`CombatProficiency`, `Trait`, `IsImmortal`, `ImmortalReviveAvailable`, `EquippedItemData.InstanceId`/`Quality`/`SpecializationBonus`/`CursedRing`）, `CursedRingSaveData`, `AutomationStateData`（Step 4 拡張項目は nullable で旧セーブ互換）, `ModeStateData`（ポリモーフィックDTO、`InBaseModeData` に `IsFullyRecovered`/`LoggedStandby`）

### Game.App（UI層）
Avalonia UIを使用したプレゼンテーション層。

#### 状態管理
- **UiState.cs**: UI向け immutable record 群（`UiState`, `PlayerSnapshot`, `InventoryItemSnapshot`, `ShopItemSnapshot`, `CraftingRecipeSnapshot`, `FacilitySnapshot` — 品質・特化補正・加工方針・最深到達/出発階層・拡張自動化設定・特性/熟練度・指輪詳細/固着/解呪コスト・不死化/加護/儀式可否に対応）
- **IUiStateStore.cs / UiStateStore.cs**: 単一状態ストア（record equality で差分検知・通知）
- **UiStateProjection.cs**: `GameEngine` から `UiState` への投影（品質・特化補正別グループ化、呪いの指輪の個体別展開、不死化評価の反映）
- **IGameCommands.cs**: パネルから `MainWindowViewModel` へのコマンド境界（`SetStartFloor`, `SetCraftingPolicy`, `EquipItemInstance`, `PurifyCursedRing`, `RetireAdventurer`, `PerformImmortalityRitual`, 拡張自動化 `Set*` を含む）

#### ViewModels
- **MainWindowViewModel.cs**: メインウィンドウのビューモデル
  - `GameEngine` を Tick し、`SyncUiState()` で `UiStateStore` を更新
  - `IGameCommands` 実装（開始、ポーション、出発階層、装備/個体装備/解呪、ショップ、加工方針/加工/強化、雇用/編成/引退/不死化儀式、施設強化、拡張自動化ルール、手動セーブ/ロード）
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
- **MainMenuPanel.axaml**: ゲーム開始・セーブロード UI
- **PlayerInfoPanel.axaml**: パーティ情報・品質/特化装備・`【不死】`/加護・最深到達階層表示
- **AutomationPanel.axaml**: 遠征ルール・拠点ルールの自動化設定 UI
- **ExpeditionPanel.axaml**: 遠征進捗・戦利品・帰還残り時間・手動撤退 UI
- **CombatPanel.axaml**: 敵情報・手動撤退 UI
- **ShopPanel.axaml**: ショップ商品一覧・購入・離脱 UI（コンパイル済みバインディング `x:DataType` 対応）
- **BasePanel.axaml**: 資源・HP回復状況・倉庫・出発階層選択・装備変更（品質/特化・解呪・魂と融合表示）・アイテム加工（方針選択・調整後費用表示）/強化・雇用/編成/引退/不死化条件＆儀式ボタン・施設強化・手動セーブ/ロード UI
- **GameLogPanel.axaml**: ゲームログ表示（最新15件）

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
4. **テスタビリティ**: ロジック層・UI状態投影層を独立してテスト可能（固定Seed決定論・RNG非消費ルール評価）
5. **拡張性**: アイテム・レシピ・加工方針・階層敵テーブル・自動化ルール・施設・モードを容易に追加可能
