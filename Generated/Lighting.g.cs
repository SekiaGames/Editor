using System;
using System.Collections.Generic;
using Godot;

namespace WorldEditor.Game.Generated;

internal sealed class DayNightTrack
{
    internal int Interpolation;
    internal float[] Frames;
    internal float[] Values;
    internal float[] InTans;
    internal float[] OutTans;
    internal int Width => Values.Length / Frames.Length;
}

internal sealed class DayNightLight
{
    internal float Start;
    internal float End;
    internal Vector3 Color;
    internal float Intensity;
    internal Vector3 AmbientColor;
    internal float AmbientIntensity;
    internal DayNightTrack Rotation;
    internal DayNightTrack ColorTrack;
    internal DayNightTrack IntensityTrack;
    internal DayNightTrack AmbientColorTrack;
    internal DayNightTrack AmbientIntensityTrack;
    internal DayNightTrack VisibilityTrack;
}
