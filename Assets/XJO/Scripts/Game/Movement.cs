using UnityEngine;

public static class Movement
{
    public const float Speed = 6f;
    public const float Tick = 0.05f;
    public const float ArenaSize = 25f;

    public static Vector3 Move(Vector3 position, PlayerInput input)
    {
        Vector3 direction = Vector3.ClampMagnitude(new Vector3(input.x, 0f, input.z), 1f);
        position += direction * (Speed * Tick);
        position.x = Mathf.Clamp(position.x, -ArenaSize, ArenaSize);
        position.z = Mathf.Clamp(position.z, -ArenaSize, ArenaSize);
        return position;
    }
}
