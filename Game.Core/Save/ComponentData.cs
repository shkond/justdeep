namespace Game.Core.Save;

/// <summary>
/// Base class for parallel component state data.
/// No derived types exist yet — add [JsonPolymorphic(TypeDiscriminatorPropertyName = "$component")]
/// together with [JsonDerivedType] attributes when the first concrete component DTO is implemented.
/// </summary>
public abstract class ComponentData { }
