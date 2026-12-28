using GTA;
using GTA.Math;
using GTA.Native;

namespace BlueLineLSPDFR
{
    public static class GlobalAI
    {
        private static int _lastGlobalTick = 0;
        private static bool _wasOnDuty = false;

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty)
            {
                if (_wasOnDuty)
                {
                    _wasOnDuty = false;
                    Game.MaxWantedLevel = 5;
                }
                return;
            }
            _wasOnDuty = true;

            if (Game.MaxWantedLevel != 0)
                Game.MaxWantedLevel = 0;
            if (Game.Player.WantedLevel > 0)
                Game.Player.WantedLevel = 0;

            if (Game.GameTime - _lastGlobalTick < 500) return;
            _lastGlobalTick = Game.GameTime;

            Ped player = Game.Player.Character;

            // Continuously enforce friendly/companion status between COP group & Player (prevents cop-on-cop or attacking you!)
            int copGroup = Function.Call<int>(Hash.GET_HASH_KEY, "COP");
            int playerGroup = player.RelationshipGroup.Hash;
            Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player.Handle, true);
            Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 0, copGroup, playerGroup); // 0 = Companion
            Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 0, playerGroup, copGroup);

            bool playerInDanger = player.IsInCombat || player.IsShooting || TrafficStopAndALPR.State == StopState.Pursuit;
            if (!playerInDanger) return;

            Ped[] nearby = World.GetNearbyPeds(player.Position, 45f);
            foreach (Ped p in nearby)
            {
                if (p == null || !p.Exists() || p == player || p.IsDead || p.IsInVehicle()) continue;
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
