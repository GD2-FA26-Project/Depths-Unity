using UnityEngine;

namespace Depths.Combat
{
    // PART OF THE CLAW CLASS (start reading in Claw.cs: the overview and every field are there).
    //
    // The rope between the sub and the claw. Only looks: it never pulls anything, TugDuel does that.
    // It follows the real distance between the two ends:
    //   - Slack: a chain of points that drift with the water, are pushed by the sub's wake, and sink slowly.
    //     Water holds a rope back more when it moves sideways than along itself (Side Drag, Along Drag).
    //   - Tight: the closer the rope is to its full length, the more it is pulled into a straight line.
    //     Under load it also gets thinner and hums.
    // While flying and reeling the rope is as long as the distance, so it stays nearly straight.
    //
    // It is tied to the mouth of the weapon's barrel (GetRopeAnchor, the weapon's Rope Start), not to the sub's
    // center, and is never drawn further in than that.
    //
    // How it is drawn: as the LineRenderer's plain line, or, when the weapon has a Chain Sprite, as chain pieces
    // laid end to end along the rope, from the claw's back to the barrel's mouth (see DrawChain).
    public partial class Claw
    {
        // How many points the rope is made of, ends included.
        private const int RopePoints = 30;

        // How many times per step the points are pulled back together. High, so a fast sub can't stretch the rope.
        private const int RopeSolverPasses = 24;

        // The rope starts to straighten when this share of its length is left as slack.
        private const float RopeTautShare = 0.19f;

        // How fast a tight rope snaps into a straight line. Higher = faster.
        private const float RopeStraightenRate = 17f;

        // How fast the hum shakes, and how many shakes fit along the rope.
        private const float RopeHumSpeed = 45f;
        private const float RopeHumDetail = 0.9f;

        // How far from the sub its wake still moves the rope, in units.
        private const float WakeRadius = 3f;

        // How many rope points after the weapon's end are led along the barrel before the rope bends away.
        private const int BarrelLeadPoints = 3;

        // How hard the rope whips when the creature breaks free, in units per physics step.
        // 0.5 throws it about half a unit sideways, gone again in a quarter of a second.
        private const float RopeSnapSpeed = 0.5f;

        // Where the rope is tied on: the mouth of the weapon's barrel, Rope Start from the sub's center along the aim.
        // Pass the sub's physics position for the rope's physics, its drawn position for drawing.
        private Vector2 GetRopeAnchor(Vector2 subCenter)
        {
            return subCenter + sub.GetAimDirection() * weapon.ropeStart;
        }

        // Sets up the rope as a straight line. Called once by Launch.
        private void CreateRope()
        {
            ropePoints = new Vector2[RopePoints];
            ropeOldPoints = new Vector2[RopePoints];
            ropeDrawnFrom = new Vector2[RopePoints];
            ropeShown = new Vector2[RopePoints];

            Vector2 subPoint = GetRopeAnchor(sub.GetPhysicsPosition());
            for (int i = 0; i < RopePoints; i++)
            {
                float along = i / (RopePoints - 1f);
                ropePoints[i] = Vector2.Lerp(subPoint, launchPosition, along);
                ropeOldPoints[i] = ropePoints[i];
                ropeDrawnFrom[i] = ropePoints[i];
            }

            line.positionCount = ropeShown.Length;
            line.enabled = weapon.chainSprite == null; // A chain replaces the plain line.
        }

        // Runs in FixedUpdate, in step with the sub and the creature.
        private void StepRope()
        {
            Vector2 subCenter = sub.GetPhysicsPosition();
            Vector2 subPoint = GetRopeAnchor(subCenter);
            Vector2 clawPoint = transform.position;
            float distance = Vector2.Distance(subPoint, clawPoint);
            float length = GetRopeLength(subCenter, distance);

            // 0 = plenty of slack, 1 = at full length. A rope of no length (the claw still in the weapon's end, right
            // after launch) counts as tight: dividing by its length would give NaN, and NaN spreads to every point of
            // the rope and makes it disappear for the rest of the shot.
            float taut = 1f;
            if (length > 0.0001f)
            {
                taut = Mathf.Clamp01(1f - (length - distance) / (RopeTautShare * length));
            }

            System.Array.Copy(ropePoints, ropeDrawnFrom, RopePoints);

            MoveRopeThroughWater(taut);
            ropePoints[0] = subPoint;
            ropePoints[RopePoints - 1] = clawPoint;
            KeepRopeFromStretching(Mathf.Max(length, distance));
            StraightenRope(subPoint, clawPoint, taut);
            LeadRopeOutOfBarrel(subPoint, Mathf.Max(length, distance));
        }

        // A rope comes out of a barrel along the barrel, then bends away. Pulls the first few points toward the
        // barrel's line: fully the first, less and less after it. Like StraightenRope, without giving them speed.
        private void LeadRopeOutOfBarrel(Vector2 anchor, float length)
        {
            Vector2 barrel = sub.GetAimDirection();
            float pieceLength = length / (RopePoints - 1);
            for (int i = 1; i <= BarrelLeadPoints && i < RopePoints - 1; i++)
            {
                float share = 1f - (i - 1f) / BarrelLeadPoints;   // 1, then smaller
                Vector2 onBarrelLine = anchor + barrel * (pieceLength * i);
                Vector2 correction = (onBarrelLine - ropePoints[i]) * share;
                ropePoints[i] += correction;
                ropeOldPoints[i] += correction;
            }
        }

        // How long the drawn rope is right now, from the weapon's end. In a duel the rope's real length is measured
        // from the sub's center (TugDuel); the piece from the center to the weapon's end is inside the turret, so
        // it is taken off. That way the drawn rope is tight exactly when the duel's rope is.
        private float GetRopeLength(Vector2 subCenter, float distanceFromAnchor)
        {
            if (duel == null)
            {
                return distanceFromAnchor;
            }
            float insideTurret = Vector2.Distance(subCenter, transform.position) - distanceFromAnchor;
            return Mathf.Max(0.01f, duel.GetRopeLength() - insideTurret);
        }

        // Each point keeps moving as it did last step, minus the water's drag. Only the inner points:
        // the two ends are held by the sub and the claw. A tight rope no longer feels the water or sinks.
        private void MoveRopeThroughWater(float taut)
        {
            float step = Time.fixedDeltaTime;
            float keptSideways = Mathf.Exp(-ropeSideDrag * step);
            float keptAlong = Mathf.Exp(-ropeAlongDrag * step);
            Vector2 sink = Vector2.down * ropeSink * step * step * (1f - taut);

            for (int i = 1; i < RopePoints - 1; i++)
            {
                Vector2 alongRope = (ropePoints[i + 1] - ropePoints[i - 1]).normalized;
                Vector2 waterMove = GetWaterVelocity(ropePoints[i]) * step * (1f - taut);

                // How the point moves compared to the water around it.
                Vector2 move = ropePoints[i] - ropeOldPoints[i] - waterMove;
                float moveAlong = Vector2.Dot(move, alongRope);
                Vector2 moveSideways = move - alongRope * moveAlong;

                ropeOldPoints[i] = ropePoints[i];
                ropePoints[i] += waterMove + alongRope * moveAlong * keptAlong + moveSideways * keptSideways + sink;
            }
        }

        // The water's speed at a point: a slow current, plus the wake dragged along behind the sub.
        private Vector2 GetWaterVelocity(Vector2 point)
        {
            float time = Time.time;
            Vector2 water;
            water.x = ropeCurrent * Mathf.Sin(point.y * 0.35f + time * 0.6f)
                + ropeCurrent * 0.5f * Mathf.Sin(point.x * 0.2f - time * 0.4f);
            water.y = ropeCurrent * 0.6f * Mathf.Sin(point.x * 0.3f + time * 0.5f);

            Vector2 fromSub = point - sub.GetPhysicsPosition();
            float wake = Mathf.Exp(-fromSub.sqrMagnitude / (WakeRadius * WakeRadius)) * ropeWake;
            return water + sub.GetVelocity() * wake;
        }

        // A rope can bend and fold, but not stretch: only pieces that are too long are pulled together.
        private void KeepRopeFromStretching(float length)
        {
            float pieceLength = length / (RopePoints - 1);
            for (int pass = 0; pass < RopeSolverPasses; pass++)
            {
                for (int i = 0; i < RopePoints - 1; i++)
                {
                    Vector2 piece = ropePoints[i + 1] - ropePoints[i];
                    float current = piece.magnitude;
                    if (current <= pieceLength)
                    {
                        continue;
                    }

                    Vector2 correction = piece * ((current - pieceLength) / current * 0.5f);
                    if (i > 0)
                    {
                        ropePoints[i] += correction;
                    }
                    if (i < RopePoints - 2)
                    {
                        ropePoints[i + 1] -= correction;
                    }
                }
            }
        }

        // Pulls the inner points toward the straight line between the ends, without giving them any speed.
        private void StraightenRope(Vector2 subPoint, Vector2 clawPoint, float taut)
        {
            float share = taut * taut * (1f - Mathf.Exp(-RopeStraightenRate * Time.fixedDeltaTime));
            for (int i = 1; i < RopePoints - 1; i++)
            {
                float along = i / (RopePoints - 1f);
                Vector2 correction = (Vector2.Lerp(subPoint, clawPoint, along) - ropePoints[i]) * share;
                ropePoints[i] += correction;
                ropeOldPoints[i] += correction;
            }
        }

        // Gives the rope a sideways whip, in an S shape. Only speed: the rope then snaps straight by itself.
        private void SnapRope()
        {
            Vector2 toClaw = (Vector2)transform.position - sub.GetPhysicsPosition();
            Vector2 sideways = new Vector2(-toClaw.y, toClaw.x).normalized;
            for (int i = 1; i < RopePoints - 1; i++)
            {
                float along = i / (RopePoints - 1f);
                ropeOldPoints[i] -= sideways * (RopeSnapSpeed * Mathf.Sin(along * Mathf.PI * 2f));
            }
        }

        // Runs in LateUpdate, before the claw turns (FaceAlongRope reads it): where each point of the rope is drawn
        // this frame, from the barrel's mouth to the claw's grip. The sub and the creature are smoothed between
        // physics steps, so the rope is too.
        private void BuildShownRope()
        {
            Vector2 subEnd = GetRopeAnchor(sub.transform.position);
            Vector2 clawEnd = transform.position;
            float smoothing = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);

            float load = 0f;
            if (duel != null)
            {
                load = duel.GetRopeLoad();
            }
            line.widthMultiplier = Mathf.Lerp(1f, ropeThinnestWidth, load);

            Vector2 toClaw = clawEnd - subEnd;
            Vector2 sideways = new Vector2(-toClaw.y, toClaw.x).normalized;

            ropeShown[0] = subEnd;
            for (int i = 1; i < RopePoints - 1; i++)
            {
                float along = i / (RopePoints - 1f);
                float hum = ropeHum * load * Mathf.Sin(along * Mathf.PI)
                    * Mathf.Sin(Time.time * RopeHumSpeed + i * RopeHumDetail);
                Vector2 point = Vector2.Lerp(ropeDrawnFrom[i], ropePoints[i], smoothing);
                ropeShown[i] = point + sideways * hum;
            }
            ropeShown[RopePoints - 1] = clawEnd;
        }

        // Runs in LateUpdate, after the claw has turned. The drawn rope ends at the claw's back (Chain Claw Gap behind
        // the grip, along the claw), so rope and claw always meet. The last rope points that would lie further in,
        // inside the claw, are drawn at its back too (only the ones at the claw's end of the rope).
        private void DrawRope()
        {
            Vector2 clawForward = transform.right;
            Vector2 clawBack = (Vector2)transform.position - clawForward * weapon.chainClawGap;
            ropeShown[RopePoints - 1] = clawBack;
            for (int i = RopePoints - 2; i > 0; i--)
            {
                if (Vector2.Dot(ropeShown[i] - clawBack, clawForward) <= 0f)
                {
                    break; // Behind the claw's back: from here on it is rope.
                }
                ropeShown[i] = clawBack;
            }

            if (weapon.chainSprite != null)
            {
                DrawChain();
                return;
            }

            for (int i = 0; i < RopePoints; i++)
            {
                line.SetPosition(i, ropeShown[i]);
            }
        }

        // Lays chain pieces along the drawn rope, from the claw's back to the barrel's mouth, without ever going into
        // the barrel:
        //   - whole pieces, one every Chain Spacing, starting at the claw's back (so the chain always meets the claw),
        //     as long as a whole piece still fits before the mouth;
        //   - what is left gets one more piece whose end is exactly at the mouth, over the piece before it.
        // Pieces are made when needed and hidden when the rope gets shorter. They are children of the claw.
        private void DrawChain()
        {
            float ropeLength = 0f;
            for (int i = 1; i < RopePoints; i++)
            {
                ropeLength += Vector2.Distance(ropeShown[i - 1], ropeShown[i]);
            }

            float half = weapon.chainSpacing * 0.5f;
            int used = 0;

            // Measured along the rope from the claw's back (where the drawn rope now ends): where the next piece's
            // middle goes.
            float middle = half;
            while (middle + half <= ropeLength)
            {
                PlaceChainPiece(used, middle);
                used++;
                middle += weapon.chainSpacing;
            }

            float chainEnd = middle - half;                    // where the last whole piece ends, toward the sub
            if (ropeLength - chainEnd > 0.01f && ropeLength > half)
            {
                PlaceChainPiece(used, ropeLength - half);      // ends exactly at the barrel's mouth
                used++;
            }

            for (int i = used; i < chainPieces.Count; i++)
            {
                chainPieces[i].enabled = false;
            }
        }

        // Shows chain piece number "index" with its middle "fromClaw" units along the drawn rope from the claw's end,
        // lying along the rope there.
        private void PlaceChainPiece(int index, float fromClaw)
        {
            Vector2 middle = GetPointAlongRope(fromClaw, out Vector2 towardClaw);
            PlaceChainPieceAt(index, middle, towardClaw);
        }

        // The point "fromClaw" units along the drawn rope (ropeShown), measured from its claw end toward the barrel.
        // Past the barrel's mouth: the mouth. "towardClaw" is the way the rope runs there, toward the claw.
        private Vector2 GetPointAlongRope(float fromClaw, out Vector2 towardClaw)
        {
            towardClaw = Vector2.right;
            float walked = 0f;
            for (int i = RopePoints - 1; i > 0; i--)
            {
                float pieceLength = Vector2.Distance(ropeShown[i], ropeShown[i - 1]);
                if (pieceLength <= 0f)
                {
                    continue;
                }
                towardClaw = ropeShown[i] - ropeShown[i - 1];
                if (fromClaw <= walked + pieceLength)
                {
                    return Vector2.Lerp(ropeShown[i], ropeShown[i - 1], (fromClaw - walked) / pieceLength);
                }
                walked += pieceLength;
            }
            return ropeShown[0];
        }

        // Shows chain piece number "index" with its middle at "middle", lying along "towardClaw".
        private void PlaceChainPieceAt(int index, Vector2 middle, Vector2 towardClaw)
        {
            if (index == chainPieces.Count)
            {
                GameObject piece = new GameObject("Chain Piece");
                piece.transform.SetParent(transform, false);
                SpriteRenderer pieceRenderer = piece.AddComponent<SpriteRenderer>();
                pieceRenderer.sprite = weapon.chainSprite;
                pieceRenderer.sortingLayerID = line.sortingLayerID; // drawn where the plain line would be:
                pieceRenderer.sortingOrder = line.sortingOrder;     // over the hull, under the claw and the turret
                chainPieces.Add(pieceRenderer);
            }

            SpriteRenderer chainPiece = chainPieces[index];
            chainPiece.enabled = true;

            // The art is drawn pointing down: turn its "down" to point along the rope, toward the claw.
            float angle = Mathf.Atan2(towardClaw.y, towardClaw.x) * Mathf.Rad2Deg + WeaponArtTurn;
            chainPiece.transform.SetPositionAndRotation(middle, Quaternion.Euler(0f, 0f, angle));
        }
    }
}
