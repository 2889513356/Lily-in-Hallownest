using System;
namespace LilyMod
{
    // UE mesh rotation distributions are turns; rates are turns/second.
    // Preserve source layer identities and emitter scale AFTER local rotation.
    // Caller retains the current presentation size; this does not affect hitboxes.
    internal static class KnightBladeGeometry
    {
        public const float PresentationScale = 4f;
        public static int Segment(int storedSegment)
        {
            int segment = storedSegment >= 5 ? storedSegment - 5 : storedSegment;
            if (segment < 0 || segment >= 5) throw new ArgumentOutOfRangeException(nameof(storedSegment));
            return segment;
        }
        public static float Pitch(KnightBladeSource.Layer layer, float age)
        {
            float turns = layer.PitchTurns;
            if (layer.RateEnabled)
                turns += BladePresentation.RotationIntegral(layer.Rate,layer.RateScale,layer.RateBias,age,layer.Life);
            return turns * (float)(2.0 * Math.PI);
        }
        public static void Point(KnightBladeSource.Layer layer, FxBladeData.Placement placement,
            float age, float u, float v, float facing, out float x, out float y)
        {
            float angle=Pitch(layer,age);
            float c=(float)Math.Cos(angle), s=(float)Math.Sin(angle);
            float px=(u-.5f)*100f*layer.SizeX, pz=v*100f*layer.SizeZ;
            float yaw=(float)Math.Cos(layer.YawTurns*2.0*Math.PI);
            float localX=(c*px-s*pz)*yaw*placement.sx;
            float localY=(s*px+c*pz)*placement.sy;
            float notify=placement.angle*(float)(Math.PI/180.0);
            float nc=(float)Math.Cos(notify), ns=(float)Math.Sin(notify);
            x=(nc*localX-ns*localY)*.005f*PresentationScale*facing;
            y=(ns*localX+nc*localY)*.005f*PresentationScale;
        }
    }
}
