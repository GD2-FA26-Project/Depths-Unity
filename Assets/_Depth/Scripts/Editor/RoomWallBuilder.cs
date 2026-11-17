using System.Collections.Generic;
using Depths.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;

namespace Depths.EditorTools
{
    /// <summary>
    /// CAVE WALLS FROM PAINTED CELLS (editor only, never in the game). Turns a room's rock cells (Room.IsRock)
    /// into smooth cave walls (see ARCHITECTURE.md, section 9, "What a room looks like"):
    ///   1. Trace:    follow the borders between rock and water cells into closed outlines, one per rock blob,
    ///                through the middle of each cell edge (so stairs become diagonals).
    ///   2. Smooth:   cut every corner (Chaikin's method), the room's Smoothing times, so diagonals become curves.
    ///   3. Bumps:    push every point in or out a little with noise, so walls look like rock, not plastic.
    ///   4. Simplify: drop points closer than PointSpacing, so SpriteShape gets a sensible number.
    ///   5. Build:    each outline becomes a rock fill (SpriteShape + PolygonCollider2D from the same points) plus
    ///                ink lines (open SpriteShapes) along the parts inside the room.
    /// The result is saved in the prefab: nothing is generated during a dive.
    ///
    /// Used by the Room Inspector (RoomEditor): MakeOutlines for the live preview while painting, Build for the
    /// "Build cave walls" button.
    ///
    /// To change...
    ///   - how round / bumpy one room's walls are:   the room's Smoothing and Bumpiness (Room Inspector)
    ///   - how long the bumps are (every room):     BumpScale
    ///   - the look (textures):       the two SpriteShape profiles at FillProfilePath and InkProfilePath
    /// </summary>
    public static class RoomWallBuilder
    {
        // The name of the room's child that holds the built walls (Build replaces it). It lives in Room, because the
        // game reads the walls from there too (Room.GetRockOutlines, for the map).
        private const string WallsChildName = Room.WallsChildName;

        private const string FillProfilePath = "Assets/_Depth/Art/Environment/Walls_Fill.asset";
        private const string InkProfilePath = "Assets/_Depth/Art/Environment/Walls_Ink.asset";

        // Walls run this many cells past the room's edge, under the neighbour's locked rock.
        // Must be smaller than Room.LockedBorder, or our rock would poke into the neighbour's water.
        private const int Pad = 1;

        private const float BumpScale = 0.15f;      // smaller = longer, gentler bumps
        private const float BumpFadeDistance = 3f;  // no bumps on the room's edge, full bumps this far in
        private const float PointSpacing = 0.5f;    // units between the points handed to SpriteShape
        private const int FillSortingOrder = 0;
        private const int InkSortingOrder = 1;

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Steps 1 to 4: the room's finished wall outlines, in units from the room's bottom-left corner.
        /// Cheap enough to call on every Scene view repaint (the preview while painting).
        ///
        /// Example:  List<string> problems = new List<string>();
        ///           List<List<Vector2>> outlines = RoomWallBuilder.MakeOutlines(room, problems);
        /// </summary>
        /// <param name="room">The room whose painted cells to use.</param>
        /// <param name="problems">Gets a plain-words line for each reason the walls can't be built.</param>
        /// <returns>One closed outline per rock blob, counterclockwise (rock on the left). Outlines that can't be
        /// built are left out.</returns>
        public static List<List<Vector2>> MakeOutlines(Room room, List<string> problems)
        {
            List<List<Vector2>> outlines = TraceOutlines(room, problems);
            for (int i = 0; i < outlines.Count; i++)
            {
                List<Vector2> outline = outlines[i];
                for (int pass = 0; pass < room.GetSmoothing(); pass++)
                {
                    outline = Smooth(outline);
                }
                AddBumps(outline, room.GetSize(), room.GetWallSeed(), room.GetBumpiness());
                outlines[i] = Simplify(outline);
            }
            return outlines;
        }

        /// <summary>
        /// Step 5: replaces the room's "Walls" child with SpriteShape walls built from the painted cells.
        /// If the cells can't make clean outlines, or the profiles are missing, logs why and changes nothing.
        ///
        /// Example:  if (RoomWallBuilder.Build(room)) { /* remove the greybox walls */ }
        /// </summary>
        /// <param name="room">The room to build walls for (best opened in Prefab Mode).</param>
        /// <returns>True if the walls were built.</returns>
        public static bool Build(Room room)
        {
            List<string> problems = new List<string>();
            List<List<Vector2>> outlines = MakeOutlines(room, problems);
            if (problems.Count > 0)
            {
                Debug.LogError($"Room {room.name}: can't build the walls.\n" + string.Join("\n", problems), room);
                return false;
            }
            SpriteShape fillProfile = AssetDatabase.LoadAssetAtPath<SpriteShape>(FillProfilePath);
            SpriteShape inkProfile = AssetDatabase.LoadAssetAtPath<SpriteShape>(InkProfilePath);
            if (fillProfile == null || inkProfile == null)
            {
                Debug.LogError("Make the two wall profiles first (Create > 2D > Sprite Shape Profile): " +
                               $"{FillProfilePath} (fill texture, no edge) and {InkProfilePath} (edge sprite, no fill).");
                return false;
            }

            Transform old = room.transform.Find(WallsChildName);
            if (old != null)
            {
                Undo.DestroyObjectImmediate(old.gameObject);
            }
            GameObject walls = new GameObject(WallsChildName);
            walls.transform.SetParent(room.transform, false);
            Undo.RegisterCreatedObjectUndo(walls, "Build cave walls");

            int wallLayer = LayerMask.NameToLayer("Walls");
            if (wallLayer < 0)
            {
                Debug.LogWarning("There is no Walls layer; the cave walls go on Default.");
                wallLayer = 0;
            }

            Vector2Int size = room.GetSize();
            foreach (List<Vector2> outline in outlines)
            {
                // The rock: a filled shape, and a solid collider from the very same points.
                GameObject rock = CreateShape("Rock", walls.transform, fillProfile, outline, true, FillSortingOrder);
                rock.layer = wallLayer;
                PolygonCollider2D collider = rock.AddComponent<PolygonCollider2D>();
                collider.pathCount = 1;
                collider.SetPath(0, outline.ToArray());

                // The ink: all round a pillar; only the parts inside the room for walls that run into the next room.
                if (IsInsideRoom(outline, size))
                {
                    CreateShape("Ink", walls.transform, inkProfile, outline, true, InkSortingOrder);
                }
                else
                {
                    foreach (List<Vector2> line in FindInkLines(outline, size))
                    {
                        CreateShape("Ink", walls.transform, inkProfile, line, false, InkSortingOrder);
                    }
                }
            }
            return true;
        }

        // ---------------------------------------------------------------- Step 1: trace

        // For every rock cell, each side facing water is an edge. Edges run with the rock on their left, so an
        // outline goes counterclockwise around its blob. Each edge is stored as start corner -> end corner; following
        // them until we're back at the start gives one outline. The outline points are the middles of the edges.
        private static List<List<Vector2>> TraceOutlines(Room room, List<string> problems)
        {
            Vector2Int size = room.GetSize();
            Dictionary<Vector2Int, Vector2Int> edges = new Dictionary<Vector2Int, Vector2Int>();

            for (int y = -Pad; y < size.y + Pad; y++)
            {
                for (int x = -Pad; x < size.x + Pad; x++)
                {
                    if (!IsRockOrPad(room, x, y))
                    {
                        continue;
                    }
                    if (!IsRockOrPad(room, x, y - 1)) AddEdge(edges, new Vector2Int(x, y), new Vector2Int(x + 1, y), problems);          // bottom
                    if (!IsRockOrPad(room, x + 1, y)) AddEdge(edges, new Vector2Int(x + 1, y), new Vector2Int(x + 1, y + 1), problems);  // right
                    if (!IsRockOrPad(room, x, y + 1)) AddEdge(edges, new Vector2Int(x + 1, y + 1), new Vector2Int(x, y + 1), problems);  // top
                    if (!IsRockOrPad(room, x - 1, y)) AddEdge(edges, new Vector2Int(x, y + 1), new Vector2Int(x, y), problems);          // left
                }
            }

            List<List<Vector2>> outlines = new List<List<Vector2>>();
            while (edges.Count > 0)
            {
                Vector2Int start = Vector2Int.zero;
                foreach (Vector2Int key in edges.Keys)
                {
                    start = key;
                    break;
                }

                List<Vector2> outline = new List<Vector2>();
                Vector2Int corner = start;
                bool closed = false;
                while (edges.ContainsKey(corner))
                {
                    Vector2Int next = edges[corner];
                    edges.Remove(corner);
                    outline.Add(((Vector2)corner + (Vector2)next) / 2f); // the middle of the edge
                    corner = next;
                    if (corner == start)
                    {
                        closed = true;
                        break;
                    }
                }

                if (!closed)
                {
                    continue; // broken by a corner-touch problem, already reported
                }
                // Around rock, outlines go counterclockwise. A clockwise one goes around a hole: water with no way out.
                if (SignedArea(outline) < 0f)
                {
                    problems.Add($"Water near ({outline[0].x:0}, {outline[0].y:0}) is closed in by rock: connect it to the cave or fill it.");
                }
                else
                {
                    outlines.Add(outline);
                }
            }
            return outlines;
        }

        // Whether a cell counts as rock for tracing. Cells up to Pad outside the room copy the nearest edge cell, so
        // walls and door openings carry on a little past the edge. Anything further out is water, so every outline
        // closes.
        private static bool IsRockOrPad(Room room, int x, int y)
        {
            Vector2Int size = room.GetSize();
            if (x < -Pad || y < -Pad || x >= size.x + Pad || y >= size.y + Pad)
            {
                return false;
            }
            return room.IsRock(Mathf.Clamp(x, 0, size.x - 1), Mathf.Clamp(y, 0, size.y - 1));
        }

        // Adds one edge. Two edges start at the same corner only where two rock cells touch diagonally, which has
        // no clear outline, so it's reported instead.
        private static void AddEdge(Dictionary<Vector2Int, Vector2Int> edges, Vector2Int from, Vector2Int to, List<string> problems)
        {
            if (edges.ContainsKey(from))
            {
                problems.Add($"Rock cells touch only at a corner at ({from.x}, {from.y}): fill or clear one of them.");
                return;
            }
            edges.Add(from, to);
        }

        // Shoelace formula: positive for a counterclockwise outline, negative for clockwise.
        private static float SignedArea(List<Vector2> outline)
        {
            float area = 0f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i];
                Vector2 b = outline[(i + 1) % outline.Count];
                area += a.x * b.y - b.x * a.y;
            }
            return area / 2f;
        }

        // ---------------------------------------------------------------- Steps 2 to 4: smooth, bumps, simplify

        // Chaikin corner cutting: each segment becomes its points at 1/4 and 3/4. Corners get rounded, straight
        // runs stay straight (which keeps door sides where they are).
        private static List<Vector2> Smooth(List<Vector2> outline)
        {
            List<Vector2> result = new List<Vector2>();
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i];
                Vector2 b = outline[(i + 1) % outline.Count];
                result.Add(Vector2.Lerp(a, b, 0.25f));
                result.Add(Vector2.Lerp(a, b, 0.75f));
            }
            return result;
        }

        // Moves each point along its normal (toward or away from the water) by Perlin noise, at most 'height' units.
        // No bumps on the room's edge, so door sides line up with the next room's.
        private static void AddBumps(List<Vector2> outline, Vector2Int roomSize, int seed, float height)
        {
            List<Vector2> original = new List<Vector2>(outline); // normals come from the unbumped shape
            int count = original.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 point = original[i];
                Vector2 along = (original[(i + 1) % count] - original[(i - 1 + count) % count]).normalized;
                Vector2 outward = new Vector2(along.y, -along.x); // right of travel = away from the rock

                float noise = Mathf.PerlinNoise(point.x * BumpScale + seed * 10f, point.y * BumpScale) * 2f - 1f;
                float distanceToEdge = Mathf.Min(Mathf.Min(point.x, point.y), Mathf.Min(roomSize.x - point.x, roomSize.y - point.y));
                float fade = Mathf.Clamp01(distanceToEdge / BumpFadeDistance);
                outline[i] = point + outward * noise * height * fade;
            }
        }

        // Keeps a point only if it's at least PointSpacing from the last one kept.
        private static List<Vector2> Simplify(List<Vector2> outline)
        {
            List<Vector2> result = new List<Vector2>();
            result.Add(outline[0]);
            for (int i = 1; i < outline.Count; i++)
            {
                if (Vector2.Distance(outline[i], result[result.Count - 1]) >= PointSpacing)
                {
                    result.Add(outline[i]);
                }
            }
            // The outline is closed: its last point mustn't sit on top of its first.
            if (result.Count > 3 && Vector2.Distance(result[result.Count - 1], result[0]) < PointSpacing)
            {
                result.RemoveAt(result.Count - 1);
            }
            return result;
        }

        // ---------------------------------------------------------------- Step 5: build

        // One SpriteShape object: a closed shape (filled) or an open line, through the given points.
        // The points are Continuous, not Linear: SpriteShape fits the edge sprite into each run of Linear points
        // separately, so with Linear points half a unit apart a 4-unit sprite would be squashed into every half
        // unit. Continuous points make the whole outline one run, so the sprite tiles along it at its own length.
        // The tangents (Catmull-Rom: a sixth of the way from the previous point to the next) curve gently between
        // the points, staying within a hair of the straight lines the collider uses.
        private static GameObject CreateShape(string objectName, Transform parent, SpriteShape profile,
                                              List<Vector2> points, bool closed, int sortingOrder)
        {
            GameObject shape = new GameObject(objectName);
            shape.transform.SetParent(parent, false);

            SpriteShapeController controller = shape.AddComponent<SpriteShapeController>(); // adds a SpriteShapeRenderer too
            controller.spriteShape = profile;
            controller.autoUpdateCollider = false; // Build sets the collider itself, from the same points
            Spline spline = controller.spline;
            spline.Clear();
            spline.isOpenEnded = !closed;
            int count = points.Count;
            for (int i = 0; i < count; i++)
            {
                spline.InsertPointAt(i, points[i]);
                spline.SetTangentMode(i, ShapeTangentMode.Continuous);
            }
            for (int i = 0; i < count; i++)
            {
                // An open line's end points have no point beyond them: use the point itself instead.
                Vector2 previous = (closed || i > 0) ? points[(i - 1 + count) % count] : points[i];
                Vector2 next = (closed || i < count - 1) ? points[(i + 1) % count] : points[i];
                Vector2 tangent = (next - previous) / 6f;
                spline.SetRightTangent(i, tangent);
                spline.SetLeftTangent(i, -tangent);
            }
            shape.GetComponent<SpriteShapeRenderer>().sortingOrder = sortingOrder;
            controller.RefreshSpriteShape();
            return shape;
        }

        // Splits an outline into the runs of points inside the room. Each run reaches one point past the room's edge
        // at both ends, so it overlaps the next room's ink line instead of leaving a gap.
        // The outline must have at least one point outside the room.
        private static List<List<Vector2>> FindInkLines(List<Vector2> outline, Vector2Int size)
        {
            int count = outline.Count;
            int firstOutside = 0;
            for (int i = 0; i < count; i++)
            {
                if (!IsInsideRoom(outline[i], size))
                {
                    firstOutside = i;
                    break;
                }
            }

            List<List<Vector2>> lines = new List<List<Vector2>>();
            List<Vector2> line = null;
            for (int step = 1; step <= count; step++) // starts after an outside point, ends on it
            {
                int i = (firstOutside + step) % count;
                if (IsInsideRoom(outline[i], size))
                {
                    if (line == null)
                    {
                        line = new List<Vector2>();
                        line.Add(outline[(i - 1 + count) % count]); // one point back, outside
                    }
                    line.Add(outline[i]);
                }
                else if (line != null)
                {
                    line.Add(outline[i]); // one point past, outside
                    lines.Add(line);
                    line = null;
                }
            }
            return lines;
        }

        private static bool IsInsideRoom(Vector2 point, Vector2Int size)
        {
            return point.x > 0f && point.y > 0f && point.x < size.x && point.y < size.y;
        }

        private static bool IsInsideRoom(List<Vector2> outline, Vector2Int size)
        {
            foreach (Vector2 point in outline)
            {
                if (!IsInsideRoom(point, size))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
