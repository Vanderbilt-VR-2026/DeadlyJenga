using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed partial class CandyArsenalEffects
    {
        sealed class WielderCurrent
        {
            public LineRenderer[] arms, deck;
            public LineRenderer ring;
            public float releaseUntil, swingUntil, nextProbe, idleArcUntil;
            public Vector3 idleContact;
            public Vector3 point, normal;
        }

        readonly Collider[] stormContacts = new Collider[16];

        // Impact already came from authority. Only classify locally unambiguous floor contacts.
        bool StormDeckContact(Vector3 point, out Vector3 normal)
        {
            normal = Vector3.up;
            const float tolerance = .015f;
            int count = Physics.OverlapSphereNonAlloc(point, tolerance, stormContacts,
                (1 << Layers.Block) | (1 << Layers.Surface) | (1 << Layers.Survivor) | 1,
                QueryTriggerInteraction.Collide);
            if (count == 0 || count == stormContacts.Length) return false;
            bool found = false;
            var ray = new Ray(point + Vector3.up * .05f, Vector3.down);
            for (int i = 0; i < count; i++)
            {
                var collider = stormContacts[i];
                if (collider.GetComponentInParent<IModeActor>() != null) return false;
                if (collider.isTrigger) continue;
                if (!collider.Raycast(ray, out var hit, .07f) ||
                    (hit.point - point).sqrMagnitude > tolerance * tolerance || hit.normal.y < .7f)
                    return false;
                if (found && Vector3.Dot(normal, hit.normal) < .95f) return false;
                normal = hit.normal;
                found = true;
            }
            return found;
        }

        void StormWielderAction(EquipmentActionFrame action)
        {
            if (string.IsNullOrEmpty(action.actor) || action.remaining < .55f ||
                action.action != EquipmentAction.Impact && action.action != EquipmentAction.Shot) return;
            var actor = MatchRuntime.Current?.FindActor(action.actor);
            if (!NetworkActors.Alive(actor) || !actor.Alive) return;
            var fx = EffectFor(action.actor, EquipmentKind.LaserAxe);
            var current = fx.current ??= new WielderCurrent();
            if (action.action == EquipmentAction.Shot)
            {
                current.swingUntil = Time.time + .18f;
                return;
            }
            if (!StormDeckContact(action.position, out var normal)) return;
            current.point = action.position;
            current.normal = normal;
            current.releaseUntil = Time.time + .28f;
        }

        LineRenderer[] StormLines(string name, int count, int points = 9)
        {
            var lines = new LineRenderer[count];
            for (int i = 0; i < count; i++)
                lines[i] = MakeLine(name + " " + (i + 1), points);
            return lines;
        }

        static void StormArc(LineRenderer line, Vector3 start, Vector3 end, int seed, float width, float jitter)
        {
            line.enabled = true;
            line.startWidth = width;
            line.endWidth = width * .40f;
            line.startColor = new Color(.76f,.96f,1f);
            line.endColor = new Color(.32f,.66f,1f,.92f);
            var axis = end - start;
            var side = Vector3.Cross(axis, Vector3.up).normalized;
            float tick = Mathf.Floor(Time.time * 18) + seed * 3.79f;
            for (int j = 0; j < 9; j++)
            {
                float t = j / 8f;
                float offset = Mathf.Sin(j * 18.3f + tick * 7.1f) * Mathf.Sin(t * Mathf.PI) * jitter;
                line.SetPosition(j, Vector3.Lerp(start,end,t) + side * offset);
            }
        }

        static void HideStormLines(LineRenderer[] lines)
        {
            if (lines == null) return;
            foreach (var line in lines) line.enabled = false;
        }

        void UpdateWielderCurrent(WeaponEffect fx, EquipmentState item, IMatchRuntime match)
        {
            var current = fx.current;
            bool pulse = current != null && Time.time < Mathf.Max(current.releaseUntil,current.swingUntil);
            // Q92: the current stays on the wielder whenever the axe is out, calmer in axe mode.
            bool visible = item.drawn && fx.model &&
                fx.model.gameObject.activeInHierarchy && match.Frame.phase == RoundPhase.Playing &&
                CandyWeaponImpacts.VisibleToAnyCamera(fx.model.position, 42);
            var actor = visible ? match.FindActor(item.actor) : null;
            if (!NetworkActors.Alive(actor) || !actor.Alive)
            {
                HideStormLines(current?.arms);
                HideStormLines(current?.deck);
                if (current?.ring) current.ring.enabled = false;
                if (current != null && !item.drawn) current.releaseUntil = current.swingUntil = 0;
                return;
            }

            current = fx.current ??= new WielderCurrent();
            var head = actor.ViewPose;
            var camera = Services.Session?.ActiveCamera;
            // The local wielder always counts as near the eye: the reported view pose can sit far from the
            // headset camera (avatar scale, rig offset), and torso arcs then sweep across the player's face.
            bool nearEye = item.actor == match.LocalActorId ||
                camera && (camera.transform.position - head.position).sqrMagnitude < .16f;
            var right = Vector3.ProjectOnPlane(head.rotation * Vector3.right, Vector3.up).normalized;
            var forward = Vector3.Cross(right,Vector3.up);
            var chest = head.position - Vector3.up * .32f + forward * .10f;
            var lines = current.arms ??= StormLines("Storm wielder current", 10);
            float width = pulse ? .02f : item.shotgun ? .014f : .011f;
            for (int i = 0; i < 2; i++)
            {
                var hand = actor.HandPose(i == 0);
                var shoulder = chest + right * (i == 0 ? -.18f : .18f);
                var wrist = Vector3.MoveTowards(hand.position, shoulder, .14f);
                StormArc(lines[i],hand.position,wrist,i,width,.017f);
                // At the wielder's own eye the arc stops at the forearm instead of crossing the face.
                if (nearEye) StormArc(lines[2+i],wrist,Vector3.MoveTowards(wrist,shoulder,.16f),i+2,width,.022f);
                else StormArc(lines[2+i],wrist,shoulder,i+2,width,.029f);
            }
            if (nearEye) lines[4].enabled = false;
            else StormArc(lines[4],chest-right*.18f,chest+right*.18f,4,width,.04f);

            var grip = actor.HandPose(item.leftHanded).position;
            StormArc(lines[5],fx.model.position,Vector3.MoveTowards(fx.model.position,grip,.22f),5,width,.014f);
            float remaining = current.releaseUntil - Time.time;
            // The observer sees branching current around the torso during release.
            // At the wielder's eye the discharge stays on the hands and floor.
            for (int i = 0; i < 2; i++)
            {
                var branch = lines[i+6];
                if (nearEye || remaining <= 0) branch.enabled = false;
                else
                {
                    float side = i == 0 ? -1 : 1;
                    var shoulder = chest + right * (.18f * side);
                    var waist = chest + right * (.11f * side) - Vector3.up * .34f;
                    StormArc(branch,shoulder,waist,i+6,width,.056f);
                }
            }
            // A brief side arc can jump to the actual deck or a nearby block at idle.
            if (!nearEye && item.shotgun && !pulse && Time.time >= current.nextProbe)
            {
                current.nextProbe = Time.time + .46f;
                var cast = (right * .65f - Vector3.up).normalized;
                if (Physics.Raycast(grip,cast,out var hit,2f,(1 << Layers.Block) | (1 << Layers.Surface),
                    QueryTriggerInteraction.Ignore))
                {
                    current.idleContact = hit.point;
                    current.idleArcUntil = Time.time + .09f;
                }
            }
            if (!nearEye && !pulse && Time.time < current.idleArcUntil)
                StormArc(lines[8],grip,current.idleContact,8,width,.045f);
            else lines[8].enabled = false;

            var rim = lines[9];
            rim.enabled = !nearEye;
            if (rim.enabled)
            {
                rim.loop = true;
                rim.startColor = rim.endColor = new Color(.50f,.74f,1f,pulse ? .9f : .40f);
                rim.startWidth = rim.endWidth = pulse ? .010f : .004f;
                for (int j = 0; j < rim.positionCount; j++)
                {
                    float a = j * (2*Mathf.PI / rim.positionCount) + Time.time*1.8f;
                    var across = right * (.20f*Mathf.Cos(a)) + forward * (.13f*Mathf.Sin(a));
                    rim.SetPosition(j,chest + across + Vector3.up * (.10f*Mathf.Sin(a+.6f)));
                }
            }
            if (remaining <= 0)
            {
                HideStormLines(current.deck);
                if (current.ring) current.ring.enabled = false;
                return;
            }
            var deck = current.deck ??= StormLines("Storm deck branch", 11);
            var tangent = Vector3.Cross(current.normal, Vector3.forward).normalized;
            var origin = current.point + current.normal * .025f;
            if (!current.ring)
            {
                current.ring = MakeLine("Storm deck shock ring",32);
                current.ring.loop = true;
            }
            var ring = current.ring;
            ring.enabled = true;
            ring.startWidth = ring.endWidth = .013f * remaining/.28f;
            ring.startColor = ring.endColor = new Color(.38f,.82f,1f,.72f);
            for (int j = 0; j < ring.positionCount; j++)
            {
                var direction = Quaternion.AngleAxis(j * (360f / ring.positionCount),current.normal) * tangent;
                ring.SetPosition(j, origin + direction * Mathf.Lerp(.07f,.77f,1 - remaining/.28f));
            }
            for (int i = 0; i < deck.Length; i++)
            {
                var direction = Quaternion.AngleAxis(i * (360f / deck.Length),current.normal) * tangent;
                float length = Mathf.Lerp(.22f,.90f,1 - remaining/.28f) * (.83f+.17f*Mathf.Sin(i*9f));
                StormArc(deck[i],origin,origin+direction*length,i,.018f*remaining/.28f,.05f);
            }
        }

        void ReleaseWielderCurrent(WielderCurrent current)
        {
            if (current?.ring) Destroy(current.ring.gameObject);
            if (current?.arms != null) foreach (var line in current.arms) Destroy(line.gameObject);
            if (current?.deck != null) foreach (var line in current.deck) Destroy(line.gameObject);
        }

        static void DestroyStormLines(LineRenderer[] lines)
        {
            if (lines == null) return;
            foreach (var line in lines) if (line) Destroy(line.gameObject);
        }
    }
}
