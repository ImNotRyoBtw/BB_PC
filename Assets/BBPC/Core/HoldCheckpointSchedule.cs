using System;
namespace BBPC.Gameplay
{
    public static class HoldCheckpointSchedule
    {
        // ARM64 fcvtzs semantics (saturating, NaN->0); the original maps +INF to int.MinValue explicitly (0x2CFA3F0).
        private static int Conv(double v) => double.IsPositiveInfinity(v) ? int.MinValue : double.IsNaN(v) ? 0 : v >= 2147483647.0 ? int.MaxValue : v <= -2147483648.0 ? int.MinValue : (int)v;
        // HoldBeatmapCellModel .ctor 0x2CFA3F0 (no validation in the original): JudgeInterval=(int)(60000/bpm*0.25); NeedJudgeCount=(int)(duration/interval); <2 -> a single checkpoint at max(ts, ts+duration-16).
        public static int[] Create(int timestamp,int duration,float bpm)
        {
            int interval=Conv((60000.0/(double)bpm)*0.25);
            int count=Conv((double)duration/(double)interval);
            if(count<2) return new[]{Math.Max(timestamp,unchecked(timestamp+duration-16))}; // GameDetailConstant static +0 =16.
            if(count>1000000) throw new ArgumentOutOfRangeException(nameof(duration)); // port-only memory guard (the original would allocate count objects)
            var checkpoints=new int[count]; for(int i=0;i<count;i++) checkpoints[i]=unchecked(timestamp+interval*(i+1));
            return checkpoints;
        }
    }
}
