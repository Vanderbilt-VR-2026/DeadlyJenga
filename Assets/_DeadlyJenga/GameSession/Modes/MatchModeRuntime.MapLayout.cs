using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        MapMatchLayout[] availableLayouts;
        MapMatchLayout authoredLayout;
        IWorldQuery layoutWorld;
        int layoutRevision=-1;
        MapMatchLayout AuthoredLayout(bool openingSpawns=false)
        {
            var world=Services.World;int revision=(world as ISyncedWorld)?.Revision??0;
            if(!ReferenceEquals(world,layoutWorld)||revision!=layoutRevision)
            {
                layoutWorld=world;layoutRevision=revision;authoredLayout=null;
                Physics.SyncTransforms();
                availableLayouts??=Resources.LoadAll<MapMatchLayout>("MapMatchLayouts");
                foreach(var candidate in availableLayouts)if(candidate&&candidate.Matches(world)){authoredLayout=candidate;break;}
            }
            if(authoredLayout&&authoredLayout.playOpeningOnly&&(!openingSpawns||!InPlayPlaylist||
                simulation.Phase!=RoundPhase.Countdown||Rules.mode is not (GameModeKind.Survival or GameModeKind.TeamTickets)))return null;
            return authoredLayout;
        }
        const float LayoutTopSpacing=7.5f;
        Vector3 LayoutPosition(Vector3 local)=>((ISyncedWorld)Services.World).Root.TransformPoint(local);
        bool TryLayoutSpawn(int team,int ordinal,string role,string actorId,out Vector3 point)
        {
            point=default;var layout=AuthoredLayout(openingSpawns:true);if(!layout)return false;
            if (Rules.spawn != SpawnRule.TeamPoles && role != "infected")
                return TryLayoutSlots(layout, layout.freeSpawns, ordinal, actorId, out point);

            var areas = layout.teams;
            if (areas == null || areas.Length == 0 || Rules.teamCount > areas.Length) return false;
            int group = team < 0 ? Mathf.Abs(ordinal) % areas.Length : team;
            if (group >= areas.Length) return false;
            int options = Rules.spawn == SpawnRule.TeamPoles && role != "infected" ? areas.Length : 1;
            for (int offset = 0; offset < options; offset++)
            {
                int index = (group + offset) % areas.Length;
                if (TryLayoutSlots(layout, areas[index]?.spawns, ordinal, actorId, out point)) return true;
            }
            return false;
        }

        bool TryLayoutSlots(MapMatchLayout layout, Vector3[] spawns, int ordinal, string actorId, out Vector3 point)
        {
            point = default;
            if(spawns==null||spawns.Length==0)return false;
            // Starts lifted onto block tops can land close together; first keep them well apart.
            for(int pass=layout.topSpawns?0:1;pass<2;pass++)
            for(int attempt=0;attempt<spawns.Length;attempt++)
            {
                int index=(Mathf.Max(0,ordinal)+attempt)%spawns.Length;
                if(!layout.TrySpawnPosition(Services.World,spawns[index],out var candidate))continue;
                if(pass==0&&NearRecentSpawn(candidate,LayoutTopSpacing))continue;
                bool onFloor = Rules.spawn == SpawnRule.TeamPoles
                    ? HasSpawnFloor(candidate)
                    : (!layout.playOpeningOnly || candidate.y > Services.World.WaterHeight(candidate) + .02f) &&
                      Physics.Raycast(candidate + Vector3.up * .25f, Vector3.down, .5f, SpawnSupportMask, QueryTriggerInteraction.Ignore);
                if (!onFloor || !SpawnClear(candidate, actorId)) continue;
                point=candidate;
                return true;
            }
            return false;
        }
        static bool ClearSpawn(Vector3 point)
        {
            int mask=(1<<Layers.Surface)|(1<<Layers.Block)|1;
            return Physics.Raycast(point+Vector3.up*.25f,Vector3.down,.5f,mask,QueryTriggerInteraction.Ignore)&&
                !Physics.CheckCapsule(point+Vector3.up*.4f,point+Vector3.up*1.65f,.32f,mask,QueryTriggerInteraction.Ignore);
        }
        bool TryLayoutFlagHomes(out Vector3[] homes)
        {
            homes=null;var layout=AuthoredLayout();if(!layout||layout.teams==null||Rules.teamCount>layout.teams.Length)return false;
            homes=new Vector3[Rules.teamCount];
            for(int i=0;i<homes.Length;i++){if(layout.teams[i]==null)return false;homes[i]=LayoutPosition(layout.teams[i].flagHome);}
            return true;
        }
    }
}
