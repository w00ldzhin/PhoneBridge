namespace PhoneBridge.Core;

public sealed record UiElement(
    int Index,
    int CenterX,
    int CenterY,
    string ShortClass,
    string Label,
    string Bounds,
    string Flags,
    string Package);