using UnityEngine;

[CreateAssetMenu(menuName = "Water/Underwater Profile")]
public sealed class WaterUnderwaterProfile : ScriptableObject
{
    [ColorUsage(false, true)] public Color scattering = new Color(0.035f, 0.23f, 0.29f);
    [Min(0f)] public float density = 0.2f;
    [Min(0.1f)] public float visibilityLimit = 80f;
    [Min(0f)] public float sunlight = 0.3f;
    [Min(0f)] public float shafts = 0f;
    [Min(1f)] public float indexOfRefraction = 1.333f;
}
