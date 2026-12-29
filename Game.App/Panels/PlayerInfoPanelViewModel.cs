using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Game.Core;

namespace Game.App.Panels;

/// <summary>
/// Displays player stats and current location info.
/// Visible when game is active (not MainMenu or GameOver).
/// </summary>
public partial class PlayerInfoPanelViewModel : PanelViewModelBase
{
    public override string PanelId => "PlayerInfo";
    public override string Title => "プレイヤー情報";

    [ObservableProperty]
    private string _playerStats = "";

    [ObservableProperty]
    private string _gameStatus = "";

    public PlayerInfoPanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands) { }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode != GameState.MainMenu
                 && state.Mode != GameState.GameOver;

        if (!IsVisible) return;

        if (state.Players.Count == 0)
        {
            PlayerStats = "【プレイヤー未設定】";
        }
        else
        {
            PlayerStats = string.Join("\n\n", state.Players.Select(player =>
            {
                var stats = $"【{player.Name}】\n" +
                            $"役職: {player.AssignedRoleName}\n" +
                            $"レベル: {player.Level}\n" +
                            $"HP: {player.CurrentHp}/{player.MaxHp}\n" +
                            $"攻撃力: {player.Attack}\n" +
                            $"防御力: {player.Defense}\n" +
                            $"運搬上限: {player.CarryCapacity:F0}\n" +
                            $"経験値: {player.Experience}/{player.Level * 100}\n" +
                            $"ゴールド: {player.Gold}";

                var s = player.EffectiveStats ?? player.Stats;
                if (s is not null)
                {
                    stats += $"\nSTR:{s.STR} DEX:{s.DEX} INT:{s.INT}";
                    stats += $"\nSEN:{s.SEN} END:{s.END} WIL:{s.WIL}";
                }

                if (!string.IsNullOrEmpty(player.RecommendedRolesSummary))
                {
                    stats += $"\n適性: {player.RecommendedRolesSummary}";
                }

                if (!string.IsNullOrEmpty(player.TraitsSummary))
                {
                    stats += $"\n特性: {player.TraitsSummary}";
                }

                if (!string.IsNullOrEmpty(player.ProficienciesSummary))
                {
                    stats += $"\n熟練: {player.ProficienciesSummary}";
                }

                if (player.EquippedWeapon is not null)
                {
                    stats += $"\n武器: {player.EquippedWeapon}";
                }
                if (player.EquippedArmor is not null)
                {
                    stats += $"\n防具: {player.EquippedArmor}";
                }
                if (player.EquippedShield is not null)
                {
                    stats += $"\n盾: {player.EquippedShield}";
                }
                if (player.EquippedLegs is not null)
                {
                    stats += $"\n足: {player.EquippedLegs}";
                }
                if (player.EquippedAccessory is not null)
                {
                    stats += $"\n装飾品: {player.EquippedAccessory}";
                }

                return stats;
            }));
        }

        GameStatus = state.Mode switch
        {
            GameState.InBase =>
                $"現在地: 拠点\n遠征回数: {state.ExpeditionCount}",
            GameState.Returning =>
                $"現在地: 帰還中 (第{state.CurrentFloor}階)\n残り時間: {state.ReturnRemainingTime:F1}秒",
            GameState.Shopping =>
                $"現在地: ダンジョン {state.CurrentFloor}階 (ショップ)\n探索した部屋: {state.RoomsExplored}/5",
            GameState.InCombat =>
                $"現在地: ダンジョン {state.CurrentFloor}階 (戦闘中)\n探索した部屋: {state.RoomsExplored}/5\n所持重量: {state.PartyCarriedWeight:F1}/{state.PartyCarryCapacity:F1}",
            _ =>
                $"現在地: ダンジョン {state.CurrentFloor}階\n探索した部屋: {state.RoomsExplored}/5\n所持重量: {state.PartyCarriedWeight:F1}/{state.PartyCarryCapacity:F1}",
        };
    }
}
