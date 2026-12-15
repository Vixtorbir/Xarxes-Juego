using System.Collections.Generic;
using UnityEngine;

public static class Movement
{
    public const float Speed = 6f;
    public const float Tick = 0.05f;
    public const float ArenaSize = 25f;
    public const float Radius = 0.5f;               // the player, seen from above

    static readonly List<Bounds> s_obstacles = new List<Bounds>();

    // The cover of the scene, the same on the host and on every client
    public static void SetObstacles(Obstacle[] obstacles)
    {
        s_obstacles.Clear();
        foreach (Obstacle obstacle in obstacles) s_obstacles.Add(obstacle.Bounds);
        s_obstacles.Sort((a, b) => a.center.x != b.center.x ? a.center.x.CompareTo(b.center.x) : a.center.z.CompareTo(b.center.z));     // same order on every PC
    }

    public static Vector3 Move(Vector3 position, PlayerInput input)
    {
        Vector3 direction = Vector3.ClampMagnitude(new Vector3(input.x, 0f, input.z), 1f);
        Vector3 step = direction * (Speed * Tick);

        position.x += step.x;                       // one axis at a time, so the player slides along a wall
        position = PushOut(position);
        position.z += step.z;
        position = PushOut(position);

        position.x = Mathf.Clamp(position.x, -ArenaSize, ArenaSize);
        position.z = Mathf.Clamp(position.z, -ArenaSize, ArenaSize);
        return position;
    }

    public static bool Blocked(Vector3 point, float radius)
    {
        foreach (Bounds b in s_obstacles)
        {
            if (point.x > b.min.x - radius && point.x < b.max.x + radius &&
                point.z > b.min.z - radius && point.z < b.max.z + radius) return true;
        }
        return false;
    }

    static Vector3 PushOut(Vector3 position)
    {
        foreach (Bounds b in s_obstacles)
        {
            float closestX = Mathf.Clamp(position.x, b.min.x, b.max.x);
            float closestZ = Mathf.Clamp(position.z, b.min.z, b.max.z);
            float dx = position.x - closestX;
            float dz = position.z - closestZ;
            float distance = Mathf.Sqrt(dx * dx + dz * dz);
            if (distance >= Radius) continue;

            if (distance > 0.0001f)
            {
                position.x = closestX + dx / distance * Radius;
                position.z = closestZ + dz / distance * Radius;
                continue;
            }

            // the centre is inside the box, out by the nearest side
            float left = position.x - b.min.x, right = b.max.x - position.x;
            float back = position.z - b.min.z, front = b.max.z - position.z;
            float nearest = Mathf.Min(Mathf.Min(left, right), Mathf.Min(back, front));
            if (nearest == left) position.x = b.min.x - Radius;
            else if (nearest == right) position.x = b.max.x + Radius;
            else if (nearest == back) position.z = b.min.z - Radius;
            else position.z = b.max.z + Radius;
        }
        return position;
    }
}
