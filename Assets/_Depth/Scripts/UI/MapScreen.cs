using System.Collections.Generic;
using Depths.Core;
using Depths.Player;
using Depths.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE MAP SCREEN: the popup that shows the level (M during the dive, or MAP in the pause menu; the game is
    /// paused while it's open). It looks like a chart taped into the journal: the whole level is drawn when the dive
    /// is built, in a hand-drawn style: ink lines along the real cave walls, on a paper wash for the open water. It
    /// starts hidden under fog (blank paper); the sub reveals it like a brush as it swims: everything within Reveal
    /// Radius of the sub shows up, with a soft edge. A rust dot marks the sub. Once the tutorial is beaten (on this
    /// dive or before), the tutorial rooms are shown in full, so the player sees they've left it behind.
    ///
    /// How it works, in three layers inside the map area (back to front):
    ///   1. THE DRAWING: drawn once, when the level is built, with UI Toolkit's vector painter (Painter2D):
    ///      each room's box filled with the water color, each rock blob filled with the background color (the same
    ///      outlines as the walls in the game: Room.GetRockOutlines), then the ink: the wall outlines inside each
    ///      room, a second faint wobbly line next to each for a sketched look, and a line across every capped door.
    ///   2. THE FOG: a small texture with one pixel per 1 × 1 unit cell of the level, in the background color.
    ///      Each cell has a "revealed" amount (0 = hidden, 1 = shown); every frame the brush raises it around the sub,
    ///      and the fog pixel is as see-through as the cell is revealed. The texture is smoothed when it's scaled up,
    ///      so the fog's edge is soft, not blocky. Updated each time the map opens.
    ///   3. THE SUB: a dot, placed each time the map opens.
    ///
    /// Owns: the map's drawing of the level, how much of it the sub has revealed this dive (updated every frame,
    ///       also while the map is closed), and showing the map.
    /// Never does: open or close itself (GameFlow decides the pause page; its X only ASKS GameFlow.ClosePausePage()),
    ///       or know how the level is built (it asks the DiveDirector: GetRooms, GetDoorLinks, GetTutorialRooms;
    ///       and each Room: its box, its doors, GetRockOutlines), or whether the tutorial is beaten (it asks GameFlow).
    ///
    /// Visibility rule: shown while GameFlow.Current.GetPausePage() is Map.
    ///
    /// The layout is in _Depth/UI/Map.uxml and its looks in Map.uss (the panel and buttons: Popup.uss).
    ///
    /// To change...
    ///   - the brush (how far it reveals, how soft its edge is), the background, water and ink colors:
    ///                                                  the Inspector of the MapScreen prefab
    ///   - how thick and how wobbly the ink is:         InkWidth, SketchWidth, SketchWobble, SketchAlpha below
    ///   - the page, the taped sheet, the key, the dot: Map.uxml / Map.uss
    ///   - how big the map is:                          MapAreaWidth, MapAreaHeight below
    ///   - what gets drawn:                             BuildDrawing() (works out the shapes), DrawLevel() (draws them)
    ///   - what is shown in full once the tutorial is beaten: RevealTutorial()
    ///   If another screen ever needs what has been revealed (e.g. a minimap on the HUD), move the reveal out of
    ///   here into one shared place, rather than copying it.
    ///
    /// Rooms with only greybox walls have no cave outlines: the map draws their box instead.
    ///
    /// Setup: the MapScreen prefab (_Depth/Prefabs/UI) in every scene with a sub: a UIDocument
    /// (Source Asset = Map.uxml, Panel Settings assigned, Sort Order 5: above the Hud, below GameFlow's fade) and
    /// this component. The scene also needs a GameFlow, and a DiveDirector for there to be anything to draw.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MapScreen : MonoBehaviour
    {
        [Header("Brush (what the sub reveals as it swims)")]
        [Tooltip("How far from the sub the map is revealed, in units. One screen is about 32 × 18 units.")]
        [Min(1f)]
        [SerializeField] private float revealRadius = 12f;

        [Tooltip("How soft the edge of the brush is, in units: the last part of Reveal Radius fades in gradually. " +
                 "0 = a hard edge.")]
        [Min(0f)]
        [SerializeField] private float revealSoftness = 4f;

        [Header("Colors")]
        [Tooltip("The map's background: the rock, the fog over unexplored parts, and everything outside the level.")]
        [SerializeField] private Color backgroundColor = new Color(0.914f, 0.878f, 0.788f, 1f);   // the journal paper

        [Tooltip("The wash of open water the sub can swim in.")]
        [SerializeField] private Color waterColor = new Color(0.847f, 0.804f, 0.690f, 1f);   // a slightly darker paper wash

        [Tooltip("The ink lines: the cave walls and the capped doors.")]
        [SerializeField] private Color inkColor = new Color(0.227f, 0.165f, 0.133f, 1f);   // the journal ink

        // Element names in Map.uxml. If you rename an element there, change it here too.
        private const string ScreenName = "map-screen";
        private const string AreaName = "map-area";
        private const string CloseButtonName = "map-close-button";

        // Classes in Map.uss, given to the pieces this script makes.
        private const string DrawingClass = "map-drawing";
        private const string FogClass = "map-fog";
        private const string SubClass = "map-sub";

        // The map area's size, in UI pixels (the screens are laid out for 1920 × 1080). Set here, not in Map.uss,
        // so the map can be laid out without waiting for UI Toolkit to measure the area.
        private const float MapAreaWidth = 1180f;
        private const float MapAreaHeight = 640f;

        // Pixels kept free between the level and the edges of the map area.
        private const float AreaPadding = 24f;

        // Cells of extra grid (and so fog) all round the level's box. Ink on the box's edge (a capped door on an
        // outer wall) and rock running a cell past it would otherwise poke out of the fog before they're explored.
        private const int GridPadding = 2;

        // The ink, in UI pixels. The sketch line is a second, thinner, fainter line that wanders around the main one,
        // like a pen going over the same wall twice.
        private const float InkWidth = 2.4f;
        private const float SketchWidth = 1f;
        private const float SketchWobble = 1.5f;   // how far the sketch line wanders from the main line
        private const float SketchAlpha = 0.5f;    // how see-through the sketch line is (0 = invisible, 1 = like the ink)

        private VisualElement screen;
        private VisualElement area;
        private VisualElement drawing;   // the level's drawing (DrawLevel paints it); covers the whole map area
        private VisualElement fog;       // the fog texture, over the level's box
        private VisualElement subDot;

        // The level as a grid of 1 × 1 unit cells, row by row from the bottom-left: index = y * gridWidth + x.
        // Made once, when the DiveDirector has built the level. The scene reloads after every dive, so each dive
        // starts with a new, fully hidden map.
        private bool isLevelBuilt;
        private Vector2 gridOrigin;      // the world position of cell (0, 0)'s bottom-left corner
        private int gridWidth;
        private int gridHeight;
        private float[] revealed;        // per cell: 0 = hidden, 1 = fully revealed

        // The fog's picture: one pixel per cell. 'fogPixels' is filled when the map opens, then copied into the texture.
        private Texture2D fogTexture;
        private Color32[] fogPixels;

        // Where the level sits in the map area (worked out once, in BuildDrawing).
        private float mapScale;          // UI pixels per world unit
        private Vector2 mapMargin;       // UI pixels from the area's top-left corner to the level's top-left corner

        // The drawing's shapes, in map-area pixels (worked out once in BuildDrawing, drawn by DrawLevel).
        private readonly List<Rect> waterBoxes = new List<Rect>();          // one per room
        private readonly List<Vector2[]> rockShapes = new List<Vector2[]>(); // closed outlines, filled
        private readonly List<Vector2[]> inkLines = new List<Vector2[]>();   // open lines, inked

        private bool isTutorialRevealed; // have the tutorial rooms been shown in full yet?

        private bool wasShowing;         // was the map showing last frame?

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the screen from Map.uxml,
        // and GameFlow has registered itself as GameFlow.Current (in its OnEnable).
        private void Start()
        {
            if (GameFlow.Current == null)
            {
                Debug.LogError("MapScreen: the scene needs a GameFlow.");
                enabled = false;
                return;
            }

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            UiClickSound.Watch(root);   // every button on this screen clicks (UiClickSound.cs)
            screen = root.Q<VisualElement>(ScreenName);
            area = root.Q<VisualElement>(AreaName);
            area.style.width = MapAreaWidth;
            area.style.height = MapAreaHeight;
            area.style.backgroundColor = backgroundColor;

            // The three layers, back to front (added in this order, so later ones are drawn on top).
            drawing = new VisualElement();
            drawing.AddToClassList(DrawingClass);
            // A drawing can't be polled: UI Toolkit calls DrawLevel whenever it needs to paint this element.
            drawing.generateVisualContent += DrawLevel;
            area.Add(drawing);

            fog = new VisualElement();
            fog.AddToClassList(FogClass);
            area.Add(fog);

            subDot = new VisualElement();
            subDot.AddToClassList(SubClass);
            area.Add(subDot);

            // A click can't be polled, so the button gets the method to run when it is clicked.
            root.Q<Button>(CloseButtonName).clicked += Close;

            screen.style.display = DisplayStyle.None;
        }

        // Every frame: build the map once the level exists, reveal around the sub; show the map only while it is
        // GameFlow's pause page, and bring it up to date when it opens. (Update still runs while the world is frozen.)
        private void Update()
        {
            if (!isLevelBuilt)
            {
                BuildDrawing();
            }
            RevealAroundSub();
            if (isLevelBuilt && !isTutorialRevealed && GameFlow.Current.IsTutorialDone())
            {
                RevealTutorial();
            }

            bool showing = GameFlow.Current.GetPausePage() == PausePage.Map;
            if (showing && !wasShowing)
            {
                ShowLatest();
                screen.style.display = DisplayStyle.Flex;
            }
            else if (!showing && wasShowing)
            {
                screen.style.display = DisplayStyle.None;
            }
            wasShowing = showing;
        }

        // The texture isn't an asset, so it must be destroyed by hand (or it stays in memory after the scene reloads).
        private void OnDestroy()
        {
            if (fogTexture != null)
            {
                Destroy(fogTexture);
            }
        }

        // ---------------------------------------------------------------- Building the map (once per dive)

        // Works out every shape of the drawing and makes the fog. Does nothing until the DiveDirector has built its
        // rooms (it does that in its Start).
        private void BuildDrawing()
        {
            DiveDirector level = DiveDirector.Current;
            if (level == null || level.GetRooms().Count == 0)
            {
                return;
            }

            // The grid covers the box around every room, plus GridPadding cells all round. Rooms are whole units in
            // size and line up with each other on whole units, so the fog's cells line up with the rooms' cells.
            Rect levelBox = GetLevelBounds(level.GetRooms());
            gridOrigin = levelBox.min - Vector2.one * GridPadding;
            gridWidth = Mathf.RoundToInt(levelBox.width) + 2 * GridPadding;
            gridHeight = Mathf.RoundToInt(levelBox.height) + 2 * GridPadding;
            revealed = new float[gridWidth * gridHeight];

            // Fit the level into the map area, keeping its shape: the same scale both ways, centered.
            float scaleX = (MapAreaWidth - 2f * AreaPadding) / gridWidth;
            float scaleY = (MapAreaHeight - 2f * AreaPadding) / gridHeight;
            mapScale = Mathf.Min(scaleX, scaleY);
            mapMargin = new Vector2((MapAreaWidth - gridWidth * mapScale) / 2f,
                                    (MapAreaHeight - gridHeight * mapScale) / 2f);

            // The drawing's shapes, room by room.
            foreach (Room room in level.GetRooms())
            {
                Rect box = room.GetBounds();
                waterBoxes.Add(ToMapRect(box));

                List<Vector2[]> outlines = room.GetRockOutlines();
                if (outlines.Count == 0)
                {
                    // Greybox walls only: no cave outline to draw, so draw the room's box.
                    inkLines.Add(ToMapPoints(new Vector2[]
                    {
                        new Vector2(box.xMin, box.yMin), new Vector2(box.xMax, box.yMin), new Vector2(box.xMax, box.yMax),
                        new Vector2(box.xMin, box.yMax), new Vector2(box.xMin, box.yMin),
                    }));
                    continue;
                }

                foreach (Vector2[] outline in outlines)
                {
                    rockShapes.Add(ToMapPoints(outline));
                    // Ink only the parts inside the room: the rest runs under the next room's rock (the next room
                    // inks its own walls), like the ink lines in the game.
                    foreach (List<Vector2> line in ClipToBox(outline, box))
                    {
                        inkLines.Add(ToMapPoints(line.ToArray()));
                    }
                }
            }
            AddCappedDoorLines(level);

            // The fog: one pixel per cell, smoothed when it's scaled up (Bilinear), so its edge is soft.
            fogTexture = new Texture2D(gridWidth, gridHeight, TextureFormat.RGBA32, false);
            fogTexture.filterMode = FilterMode.Bilinear;
            fogTexture.wrapMode = TextureWrapMode.Clamp;
            fogPixels = new Color32[gridWidth * gridHeight];
            fog.style.backgroundImage = new StyleBackground(fogTexture);
            fog.style.left = mapMargin.x;
            fog.style.top = mapMargin.y;
            fog.style.width = gridWidth * mapScale;
            fog.style.height = gridHeight * mapScale;

            isLevelBuilt = true;
            drawing.MarkDirtyRepaint();   // ask UI Toolkit to paint the drawing (DrawLevel) with the new shapes
        }

        // A door that leads nowhere is closed by a door cap in the game, so the map closes it with an ink line across
        // its opening. A door is connected if one of the DiveDirector's door links is at its position.
        private void AddCappedDoorLines(DiveDirector level)
        {
            List<DoorLink> links = level.GetDoorLinks();
            foreach (Room room in level.GetRooms())
            {
                for (int door = 0; door < room.GetDoorCount(); door++)
                {
                    Vector2 center = (Vector2)room.transform.position + room.GetDoorOffset(door);
                    if (IsConnected(links, center))
                    {
                        continue;
                    }

                    DoorSide side = room.GetDoorSide(door);
                    Vector2 along = (side == DoorSide.Left || side == DoorSide.Right) ? Vector2.up : Vector2.right;
                    Vector2 half = along * (Room.DoorWidth / 2f);
                    inkLines.Add(ToMapPoints(new Vector2[] { center - half, center + half }));
                }
            }
        }

        // Whether a connected door is at this position.
        private static bool IsConnected(List<DoorLink> links, Vector2 doorPosition)
        {
            foreach (DoorLink link in links)
            {
                if (Vector2.Distance(link.position, doorPosition) < 0.1f)
                {
                    return true;
                }
            }
            return false;
        }

        // Cuts a closed outline into the open lines that lie inside the box. Each line ends exactly on the box's
        // edge. An outline that is all inside (a pillar) comes back whole, closed.
        private static List<List<Vector2>> ClipToBox(Vector2[] outline, Rect box)
        {
            List<List<Vector2>> lines = new List<List<Vector2>>();
            int count = outline.Length;

            int firstOutside = -1;
            for (int i = 0; i < count; i++)
            {
                if (!IsInside(box, outline[i]))
                {
                    firstOutside = i;
                    break;
                }
            }
            if (firstOutside < 0)
            {
                List<Vector2> loop = new List<Vector2>(outline);
                loop.Add(outline[0]);
                lines.Add(loop);
                return lines;
            }

            // Walk once around, starting just after an outside point and ending on it, so every line gets closed.
            List<Vector2> line = null;
            for (int step = 1; step <= count; step++)
            {
                int i = (firstOutside + step) % count;
                int previous = (i - 1 + count) % count;
                if (IsInside(box, outline[i]))
                {
                    if (line == null)
                    {
                        line = new List<Vector2>();
                        line.Add(PointOnEdge(outline[i], outline[previous], box));   // where it comes in
                    }
                    line.Add(outline[i]);
                }
                else if (line != null)
                {
                    line.Add(PointOnEdge(outline[previous], outline[i], box));       // where it goes out
                    lines.Add(line);
                    line = null;
                }
            }
            return lines;
        }

        // Whether a point is inside the box (points on its edge count as inside).
        private static bool IsInside(Rect box, Vector2 point)
        {
            const float slack = 0.01f;
            return point.x >= box.xMin - slack && point.x <= box.xMax + slack &&
                   point.y >= box.yMin - slack && point.y <= box.yMax + slack;
        }

        // The point where the segment from 'inside' to 'outside' crosses the box's edge (found by halving the
        // segment until it's close enough).
        private static Vector2 PointOnEdge(Vector2 inside, Vector2 outside, Rect box)
        {
            float low = 0f;    // a fraction of the way known to be inside
            float high = 1f;   // a fraction of the way known to be outside
            for (int i = 0; i < 12; i++)
            {
                float middle = (low + high) / 2f;
                if (IsInside(box, Vector2.Lerp(inside, outside, middle)))
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }
            return Vector2.Lerp(inside, outside, low);
        }

        // ---------------------------------------------------------------- The drawing (painted by UI Toolkit)

        // Paints the level: water, then rock over it, then the ink on top. UI Toolkit calls this when the drawing
        // element needs painting (after MarkDirtyRepaint) and keeps the result, so it isn't redrawn every frame.
        // Coordinates are map-area pixels (the drawing covers the whole area).
        private void DrawLevel(MeshGenerationContext context)
        {
            if (!isLevelBuilt)
            {
                return;
            }
            Painter2D painter = context.painter2D;

            // 1. The water: each room's box.
            painter.fillColor = waterColor;
            foreach (Rect box in waterBoxes)
            {
                painter.BeginPath();
                painter.MoveTo(new Vector2(box.xMin, box.yMin));
                painter.LineTo(new Vector2(box.xMax, box.yMin));
                painter.LineTo(new Vector2(box.xMax, box.yMax));
                painter.LineTo(new Vector2(box.xMin, box.yMax));
                painter.ClosePath();
                painter.Fill();
            }

            // 2. The rock, over the water, in the background color.
            painter.fillColor = backgroundColor;
            foreach (Vector2[] shape in rockShapes)
            {
                painter.BeginPath();
                painter.MoveTo(shape[0]);
                for (int i = 1; i < shape.Length; i++)
                {
                    painter.LineTo(shape[i]);
                }
                painter.ClosePath();
                painter.Fill();
            }

            // 3. The ink: the main lines, then a faint sketch line wandering around each.
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;

            painter.strokeColor = inkColor;
            painter.lineWidth = InkWidth;
            for (int i = 0; i < inkLines.Count; i++)
            {
                StrokeLine(painter, inkLines[i], 0f, i);
            }

            Color sketchColor = inkColor;
            sketchColor.a *= SketchAlpha;
            painter.strokeColor = sketchColor;
            painter.lineWidth = SketchWidth;
            for (int i = 0; i < inkLines.Count; i++)
            {
                StrokeLine(painter, inkLines[i], SketchWobble, i);
            }
        }

        // Inks one line through the points. 'wobble' > 0 shifts every point a little, by an amount that drifts
        // smoothly along the line (so it wanders, not zigzags). 'seed' makes each line wander differently, and the
        // same way every time it's painted.
        private static void StrokeLine(Painter2D painter, Vector2[] points, float wobble, int seed)
        {
            painter.BeginPath();
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 shift = new Vector2(Mathf.Sin(i * 0.35f + seed * 1.7f), Mathf.Cos(i * 0.27f + seed * 2.3f)) * wobble;
                if (i == 0)
                {
                    painter.MoveTo(points[i] + shift);
                }
                else
                {
                    painter.LineTo(points[i] + shift);
                }
            }
            painter.Stroke();
        }

        // ---------------------------------------------------------------- The brush (every frame)

        // Reveals the cells around the sub: fully within (revealRadius - revealSoftness), fading out to nothing at
        // revealRadius. A cell never gets hidden again.
        private void RevealAroundSub()
        {
            if (!isLevelBuilt || Submarine.Current == null)
            {
                return;
            }

            Vector2 center = (Vector2)Submarine.Current.transform.position - gridOrigin;   // in cells
            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - revealRadius));
            int maxX = Mathf.Min(gridWidth - 1, Mathf.CeilToInt(center.x + revealRadius));
            int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - revealRadius));
            int maxY = Mathf.Min(gridHeight - 1, Mathf.CeilToInt(center.y + revealRadius));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float distance = Vector2.Distance(center, new Vector2(x + 0.5f, y + 0.5f));
                    float amount;
                    if (revealSoftness <= 0f)
                    {
                        amount = distance <= revealRadius ? 1f : 0f;
                    }
                    else
                    {
                        amount = Mathf.Clamp01((revealRadius - distance) / revealSoftness);
                    }

                    int i = y * gridWidth + x;
                    if (amount > revealed[i])
                    {
                        revealed[i] = amount;
                    }
                }
            }
        }

        // Shows every tutorial room in full, plus one cell all round so the ink on their outer walls isn't cut off.
        // Runs once, on the first frame the tutorial counts as beaten (straight away on later dives).
        private void RevealTutorial()
        {
            isTutorialRevealed = true;
            foreach (Room room in DiveDirector.Current.GetTutorialRooms())
            {
                Rect box = room.GetBounds();
                int minX = Mathf.Max(0, Mathf.FloorToInt(box.xMin - gridOrigin.x) - 1);
                int maxX = Mathf.Min(gridWidth - 1, Mathf.CeilToInt(box.xMax - gridOrigin.x));
                int minY = Mathf.Max(0, Mathf.FloorToInt(box.yMin - gridOrigin.y) - 1);
                int maxY = Mathf.Min(gridHeight - 1, Mathf.CeilToInt(box.yMax - gridOrigin.y));
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        revealed[y * gridWidth + x] = 1f;
                    }
                }
            }
        }

        // ---------------------------------------------------------------- When the map opens

        // Brings the fog and the sub's dot up to date. Nothing changes while the map is open (the world is frozen),
        // so this runs once per opening.
        private void ShowLatest()
        {
            if (!isLevelBuilt)
            {
                Debug.LogWarning("MapScreen: nothing to draw. The scene needs a DiveDirector that has built its rooms.");
                subDot.style.display = DisplayStyle.None;
                return;
            }

            // The fog: background color, as see-through as each cell is revealed.
            Color32 fogColor = backgroundColor;
            for (int i = 0; i < revealed.Length; i++)
            {
                fogColor.a = (byte)Mathf.RoundToInt(255f * (1f - revealed[i]));
                fogPixels[i] = fogColor;
            }
            fogTexture.SetPixels32(fogPixels);
            fogTexture.Apply();

            Submarine sub = Submarine.Current;
            if (sub == null)
            {
                subDot.style.display = DisplayStyle.None;
                return;
            }
            Vector2 at = ToMapPoint(sub.transform.position);
            subDot.style.display = DisplayStyle.Flex;
            subDot.style.left = at.x;   // Map.uss centers the dot on this point
            subDot.style.top = at.y;
        }

        // ---------------------------------------------------------------- Helpers

        // A point in the world → a point in the map area, in UI pixels from its top-left corner.
        // The world's y points up and the UI's y points down, so y is flipped.
        private Vector2 ToMapPoint(Vector2 world)
        {
            Vector2 local = world - gridOrigin;   // in units, from the level's bottom-left
            float x = mapMargin.x + local.x * mapScale;
            float y = mapMargin.y + (gridHeight - local.y) * mapScale;
            return new Vector2(x, y);
        }

        private Vector2[] ToMapPoints(Vector2[] world)
        {
            Vector2[] points = new Vector2[world.Length];
            for (int i = 0; i < world.Length; i++)
            {
                points[i] = ToMapPoint(world[i]);
            }
            return points;
        }

        // A box in the world → the same box in the map area (UI pixels).
        private Rect ToMapRect(Rect world)
        {
            Vector2 topLeft = ToMapPoint(new Vector2(world.xMin, world.yMax));
            return new Rect(topLeft, world.size * mapScale);
        }

        // The smallest box around every room of the level, in world units.
        private static Rect GetLevelBounds(List<Room> rooms)
        {
            Rect bounds = rooms[0].GetBounds();
            foreach (Room room in rooms)
            {
                Rect box = room.GetBounds();
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, box.xMin), Mathf.Min(bounds.yMin, box.yMin),
                                         Mathf.Max(bounds.xMax, box.xMax), Mathf.Max(bounds.yMax, box.yMax));
            }
            return bounds;
        }

        // ---------------------------------------------------------------- Buttons

        // The X tag: only a request. GameFlow goes back to the pause menu, or to the dive if the map was opened with M;
        // Update then hides the screen.
        private void Close()
        {
            GameFlow.Current.ClosePausePage();
        }
    }
}
