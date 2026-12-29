namespace Game.Core.Adventurers;

/// <summary>
/// 冒険者特性のインターフェース。
/// 各実装はゲームエンジンから呼び出されるフックや補正値を提供する。
/// </summary>
public interface ITrait
{
    TraitType Type { get; }
    string DisplayName { get; }
    string Description { get; }
}
