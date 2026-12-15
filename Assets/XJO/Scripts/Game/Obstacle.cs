using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class Obstacle : MonoBehaviour
{
    public Bounds Bounds { get { return GetComponent<BoxCollider>().bounds; } }
}
