using UnityEngine;

namespace Dungeon
{
    // Real-time clock for UI animation. While the trailer is being recorded it steps one frame at a time,
    // so typing, fades and the night walk play at the same speed in the video as in the game.
    public static class Clock
    {
        public static bool Locked { get; private set; }
        static float t;
        static int lastFrame;

        public static float Unscaled
        {
            get
            {
                if (!Locked) return Time.unscaledTime;
                if (Time.frameCount != lastFrame) { t += (Time.frameCount - lastFrame) * Time.captureDeltaTime; lastFrame = Time.frameCount; }
                return t;
            }
        }

        public static float UnscaledDelta => Locked ? Time.captureDeltaTime : Time.unscaledDeltaTime;

        public static void Lock(float frameTime)
        {
            t = Time.unscaledTime;
            lastFrame = Time.frameCount;
            Time.captureDeltaTime = frameTime;
            Locked = true;
        }

        public static void Unlock()
        {
            Locked = false;
            Time.captureDeltaTime = 0;
        }
    }
}
