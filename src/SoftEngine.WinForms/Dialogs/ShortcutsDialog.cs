namespace SoftEngine.WinForms.Dialogs;

internal sealed class ShortcutsDialog : Form
{
    private sealed record Section(string Title, (string Keys, string Action)[] Rows);

    private static readonly Section[] Reference =
    [
        new("Camera", [
            ("Left- or middle-drag", "Orbit around what the view is centred on"),
            ("Right-drag, or Shift+drag", "Pan"),
            ("Ctrl+drag, or left + right", "Move in and out"),
            ("Wheel", "Move toward the cursor, or away"),
            ("Numpad .", "Centre on the picked mesh, or on everything"),
            ("W A S D", "Fly forward, left, back, right"),
            ("Q / E", "Fly down / up"),
            ("Arrow keys", "The same fly, for a keyboard without a comfortable WASD"),
            ("Shift (held)", "Four times faster — flying and the wheel both"),
            ("Ctrl (held)", "Four times finer"),
            ("Home", "Back to the framing the world loaded with"),
        ]),

        new("Aiming the view", [
            ("Numpad 1 / Ctrl+1", "Front (+Z) / Back (−Z)"),
            ("Numpad 3 / Ctrl+3", "Right (+X) / Left (−X)"),
            ("Numpad 7 / Ctrl+7", "Top (+Y) / Bottom (−Y)"),
            ("Numpad 9", "Swing round to the opposite side"),
            ("Numpad 5", "Without perspective, and back"),
            ("Numpad 4 / 6", "Turn 15° on the turntable"),
            ("Numpad 8 / 2", "Tip 15° towards the viewer / away"),
            ("X · Shift+X", "Turn 15° about world X, and back"),
            ("Y · Shift+Y", "Turn 15° about world Y, and back"),
            ("Z · Shift+Z", "Turn 15° about world Z, and back"),
            ("Ctrl+= / Ctrl+−", "Zoom in / out"),
            ("Ctrl+0", "Reset the zoom to 100%"),
        ]),

        new("Picking and editing", [
            ("Left-click", "Probe the pixel and pick the mesh under it"),
            ("Shift+click", "Add another to the selection, or take it out"),
            ("Ctrl+A", "Select every visible object"),
            ("Esc", "Clear the selection — and hand S and X back to the camera"),
            ("Ctrl+Tab / Ctrl+Shift+Tab", "Select the next / previous visible object"),
            ("Shift+A", "Add a primitive at the centre of the view — plane, cube, sphere…"),
            ("Drag a gizmo handle", "Move, turn or stretch the picked mesh"),
            ("Ctrl+Z / Ctrl+Shift+Z", "Undo / redo an edit — the Edit menu names it (Ctrl+Y redoes too)"),
            ("Ctrl+G", "Snap edits to a grid: whole units, 15°, tenths of scale"),
        ]),

        new("With a mesh selected", [
            ("G", "Move it with the cursor — no handle to grab"),
            ("R", "Turn it with the cursor, about the view axis"),
            ("S", "Scale it with the cursor (S flies the camera back when nothing is selected)"),
            ("X · Del", "Delete it (X turns the view when nothing is selected)"),
            ("X / Y / Z", "During a G, R or S: hold the gesture to that world axis"),
            ("0–9 . −", "During a G, R or S: type the distance, angle or factor instead"),
            ("Shift+D", "Duplicate it, and move the copy"),
            ("Ctrl+J", "Join the other selected objects into the last one selected"),
            ("Click · Enter", "Confirm the move, turn or scale"),
            ("Esc · right-click", "Put it back where it was"),
            ("Alt+G / Alt+R / Alt+S", "Clear its location / rotation / scale — undoably"),
            ("H / Alt+H", "Hide it / show everything hidden"),
        ]),

        new("Edit Mode", [
            ("Tab", "Shape the selected object, and back to Object Mode"),
            ("1 / 2 / 3", "Select vertices / edges / faces"),
            ("Click · Shift+click", "Select one / add it or take it out"),
            ("Double-click", "Select the loop an edge belongs to (Alt+click too)"),
            ("A / Alt+A / Ctrl+I", "Select all / none / the rest"),
            ("B", "Select with a box; hold Ctrl on letting go to deselect"),
            ("L / Ctrl+L", "Select what is connected to the face under the cursor / to the selection"),
            ("Ctrl+Numpad + / −", "Grow / shrink the selection"),
            ("Alt+Z", "See and select through the surface"),
            ("G / R / S", "Move, turn or scale what is selected"),
            ("E", "Extrude"),
            ("I", "Inset faces"),
            ("Ctrl+B", "Bevel edges"),
            ("Ctrl+R", "Loop cut — the wheel sets how many"),
            ("F", "Make a face from the selected vertices"),
            ("M", "Merge the selected vertices at their centre"),
            ("Shift+D / P", "Duplicate / split off into an object of its own"),
            ("Shift+N", "Turn faces to point outward"),
            ("X · Del", "Delete vertices, edges or faces, or dissolve edges"),
        ]),

        new("Files", [
            ("Ctrl+M", "Load a bundled world"),
            ("Ctrl+O", "Open a model file (.obj, .dae, .gltf, .glb)"),
            ("Ctrl+S", "Save the scene as JSON"),
            ("Ctrl+Q", "Quit"),
            ("Drop a file on the viewport", "Loads it — model, scene or panorama, by extension"),
        ]),

        new("Animation", [
            ("Space", "Play / pause"),
            ("Shift+← / Shift+→", "Jump to the first / last frame"),
            ("Drag the timeline", "Scrub to a frame; playback resumes where it was"),
        ]),

        new("Window and debugger", [
            ("Ctrl+1 … Ctrl+4", "Layout, Shading, Rendering, Debugging workspace"),
            ("N / T", "Show or hide the sidebar (outliner and properties) / the toolbar"),
            ("Ctrl+Space · F11", "Maximize the viewport — press again to put everything back"),
            ("Ctrl+← / Ctrl+→", "Step back and forward through kept frames"),
            ("Ctrl+End", "Follow the newest frame again"),
            ("F12", "Render the viewport to a PNG"),
            ("F1", "This list"),
        ]),
    ];

    public ShortcutsDialog()
    {
        Text = "Keyboard and mouse";
        Icon = Theme.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        SizeGripStyle = SizeGripStyle.Show;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(620, 700);
        MinimumSize = new Size(520, 360);
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9.75f);

        var stack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Location = Point.Empty,
            Margin = Padding.Empty,
            BackColor = Theme.Background,
        };

        foreach (var section in Reference)
        {
            stack.Controls.Add(BuildHeader(section.Title));
            stack.Controls.Add(BuildRows(section.Rows));
        }

        var host = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(18, 12, 18, 12),
            BackColor = Theme.Background,
        };

        host.Controls.Add(stack);

        void FitStack(object? sender, EventArgs e) =>
            stack.MaximumSize = stack.MinimumSize = new Size(
                Math.Max(240, host.ClientSize.Width - host.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth),
                0);

        host.Resize += FitStack;
        FitStack(this, EventArgs.Empty);

        var close = new Button
        {
            Text = "Close",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(104, 36),
            Padding = new Padding(16, 6, 16, 6),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Color.White,
            Margin = Padding.Empty,
            UseVisualStyleBackColor = false,
            DialogResult = DialogResult.OK,
        };

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(18, 10, 18, 14),
            BackColor = Theme.Background,
        };

        footer.Controls.Add(close);

        Controls.Add(host);
        Controls.Add(footer);

        AcceptButton = close;
        CancelButton = close;
    }

    private static Label BuildHeader(string title) => new()
    {
        Text = title.ToUpperInvariant(),
        AutoSize = true,
        Font = new Font("Segoe UI", 8f, FontStyle.Bold),
        ForeColor = Theme.TextSecondary,
        Margin = new Padding(2, 14, 0, 6),
    };

    private static TableLayoutPanel BuildRows((string Keys, string Action)[] rows)
    {
        var table = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = rows.Length,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            BackColor = Theme.Background,
        };

        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190f));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        for (var i = 0; i < rows.Length; i++)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            table.Controls.Add(new Label
            {
                Text = rows[i].Keys,
                AutoSize = true,
                Font = new Font("Consolas", 9.5f),
                ForeColor = Theme.TextPrimary,
                Margin = new Padding(2, 4, 8, 4),
            }, 0, i);

            table.Controls.Add(new Label
            {
                Text = rows[i].Action,
                AutoSize = true,
                Dock = DockStyle.Fill,
                ForeColor = Theme.TextSecondary,
                Margin = new Padding(0, 4, 2, 4),
            }, 1, i);
        }

        return table;
    }
}
