namespace UnityEngine
{
    public struct Vector2 { public float x, y; }
    public struct Vector3 { public float x, y, z; }
    public struct Quaternion { public float x, y, z, w; }

    public static class Debug
    {
        public static void LogWarning(object message) { System.Console.WriteLine("Photon warning: " + message); }
        public static void LogError(object message) { System.Console.WriteLine("Photon error: " + message); }
    }
}
