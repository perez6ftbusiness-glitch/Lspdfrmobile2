using GTA;
using GTA.Math;
using GTA.Native;

namespace BlueLineLSPDFR
{
    public static class GlobalAI
    {
        private static int _lastGlobalTick = 0;

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty) return;

            if (Game.Player.WantedLevel > 0)
            {
                Game.Player.WantedLevel = 0;
            }

            if (Game.GameTime - _lastGlobalTick < 650) return;
            _lastGlobalTick = Game.GameTime;

            Ped player = Game.Player.Character;
            bool playerInDanger = player.IsInCombat || player.IsShooting || TrafficStopAndALPR.State == StopState.Pursuit;

            if (!playerInDanger) return;

            Ped[] nearby = World.GetNearbyPeds(player.Position, 45f);
            foreach (Ped p in nearby)
            {
                if (p == null || !p.Exists() || p == player || p.IsDead) continue;
                int pedType = Function.Call<int>(Hash.GET_PED_TYPE, p.Handle);
                if (pedType == 6)
                {
                    p.RelationshipGroup = player.RelationshipGroup;
                    if (TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists()
                        && !TrafficStopAndALPR.TargetDriver.IsDead && !p.IsInCombat)
                    {
                        Function.Call(Hash.TASK_COMBAT_PED, p.Handle, TrafficStopAndALPR.TargetDriver.Handle, 0, 16);
                    }
                }
            }
        }
    }
}
