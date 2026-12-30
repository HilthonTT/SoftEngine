using SoftEngine.Core.Geometry;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Modeling.Modifiers;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Serialization;
using System.Numerics;
using System.Reflection;

namespace SoftEngine.WinForms.Tests;

/// <summary>
/// The editor worked through its own key handler and frames drawn off screen. Nothing here sends
/// input to the desktop, and the window is never shown.
/// </summary>
public sealed class EditorTests
{
    /// <summary>Runs a test on a thread of the kind a window needs, against settings of its own.</summary>
    private static void OnWindow(Action<MainScreen, Panel3D> test)
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            var settings = Path.Combine(Path.GetTempPath(), $"softengine-test-{Guid.NewGuid():N}.json");
            Environment.SetEnvironmentVariable("SOFTENGINE_VIEWER_SETTINGS", settings);

            try
            {
                using var window = new MainScreen();
                var panel = (Panel3D)typeof(MainScreen)
                    .GetField("panel3D1", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;

                panel.Dock = DockStyle.None;
                panel.Size = new Size(400, 300);

                var world = new SimpleWorld();
                world.Meshes.Add(new Core.Geometry.Primitives.Box(2f, 2f, 2f));
                world.Meshes.Add(new Core.Geometry.Primitives.Box(1f, 1f, 1f) { Position = new Vector3(3f, 0f, 0f) });

                panel.Scene!.World = world;
                panel.Scene.Camera.Position = new Vector3(0f, 0f, -10f);
                panel.ReferenceDistance = 10f;

                Draw(panel);
                test(window, panel);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                File.Delete(settings);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw new InvalidOperationException(failure.ToString(), failure);
        }
    }

    private static Bitmap Draw(Panel3D panel)
    {
        var bitmap = new Bitmap(panel.Width, panel.Height);
        panel.DrawToBitmap(bitmap, new Rectangle(Point.Empty, panel.Size));
        return bitmap;
    }

    private static void Type(Panel3D panel, string text)
    {
        foreach (var character in text)
        {
            Assert.True(panel.TypeIntoTool(character));
        }
    }

    private static List<IMesh> Meshes(Panel3D panel) => panel.Scene!.World.Meshes;

    private static void Menu(MainScreen window, string field) =>
        ((ToolStripMenuItem)typeof(MainScreen).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!).PerformClick();

    [Fact]
    public void ExtrudingAFace_ByKeys_ThenUndoing() => OnWindow((window, panel) =>
    {
        var box = (Mesh)Meshes(panel)[0];
        panel.SelectMesh(box);

        Assert.True(window.HandleEditorKey(Keys.Tab));
        Assert.True(window.HandleEditorKey(Keys.D3));
        Assert.True(window.HandleEditorKey(Keys.Alt | Keys.A));
        Draw(panel);

        panel.EditClick(new Point(200, 150), extend: false, loop: false);
        Assert.Equal(Vector3.UnitZ, panel.EditSession!.Normal);

        Assert.True(window.HandleEditorKey(Keys.E));
        Type(panel, "1,5");
        panel.FinishRunningTool(keep: true);

        Assert.Equal(10, panel.EditSession.Cage.Faces.Length);
        Assert.Equal(2.5f, box.Vertices.Max(at => at.Z), 1e-4f);

        Menu(window, "mnuUndo");
        Assert.NotNull(panel.EditSession);
        Assert.Equal(1f, box.Vertices.Max(at => at.Z), 1e-4f);

        Menu(window, "mnuRedo");
        Assert.Equal(2.5f, box.Vertices.Max(at => at.Z), 1e-4f);

        Assert.True(window.HandleEditorKey(Keys.Tab));
        Assert.Null(panel.EditSession);
    });

    [Fact]
    public void ACancelledExtrude_LeavesTheMeshAlone() => OnWindow((window, panel) =>
    {
        var box = (Mesh)Meshes(panel)[0];
        var before = box.Geometry;
        panel.SelectMesh(box);

        window.HandleEditorKey(Keys.Tab);
        window.HandleEditorKey(Keys.D3);
        window.HandleEditorKey(Keys.E);
        Type(panel, "3");
        panel.FinishRunningTool(keep: false);

        Assert.Equal(before, box.Geometry);
        Assert.False(panel.IsToolRunning);
        Assert.False(panel.History!.CanUndo);
    });

    [Fact]
    public void InsetAndBevel_TakeATypedSize() => OnWindow((window, panel) =>
    {
        panel.SelectMesh(Meshes(panel)[0]);
        window.HandleEditorKey(Keys.Tab);
        window.HandleEditorKey(Keys.D3);

        window.HandleEditorKey(Keys.Control | Keys.B);
        Type(panel, "0.2");
        panel.FinishRunningTool(keep: true);
        Assert.Equal(26, panel.EditSession!.Cage.Faces.Length);

        window.HandleEditorKey(Keys.Alt | Keys.A);
        Draw(panel);
        panel.EditClick(new Point(200, 150), extend: false, loop: false);
        window.HandleEditorKey(Keys.I);
        Type(panel, "0.1");
        panel.FinishRunningTool(keep: true);
        Assert.Equal(30, panel.EditSession.Cage.Faces.Length);
    });

    [Fact]
    public void BoxSelect_TakesOnlyWhatShows_UnlessSeeingThrough() => OnWindow((window, panel) =>
    {
        panel.SelectMesh(Meshes(panel)[0]);
        window.HandleEditorKey(Keys.Tab);
        window.HandleEditorKey(Keys.Alt | Keys.A);
        Draw(panel);

        panel.SelectBox(new Rectangle(0, 0, 399, 299), remove: false);
        Assert.Equal(4, panel.EditSession!.Selection.Vertices.Count);

        window.HandleEditorKey(Keys.Alt | Keys.Z);
        panel.SelectBox(new Rectangle(0, 0, 399, 299), remove: false);
        Assert.Equal(8, panel.EditSession.Selection.Vertices.Count);

        panel.SelectBox(new Rectangle(0, 0, 200, 299), remove: true);
        Assert.Equal(4, panel.EditSession.Selection.Vertices.Count);
    });

    [Fact]
    public void Join_ThenUndo_BringsBothBack() => OnWindow((window, panel) =>
    {
        var (first, second) = ((Mesh)Meshes(panel)[0], (Mesh)Meshes(panel)[1]);
        panel.SelectMeshes([first, second]);

        window.HandleEditorKey(Keys.Control | Keys.J);

        Assert.Same(second, Assert.Single(Meshes(panel)));
        Assert.Equal(12, second.Model!.Cage.Faces.Length);
        Assert.Equal(-4f, second.Vertices.Min(at => at.X), 1e-4f);

        Menu(window, "mnuUndo");
        Assert.Equal([first, second], Meshes(panel));
        Assert.Null(second.Model);
    });

    [Fact]
    public void Duplicate_IsOneStepWithItsMove() => OnWindow((window, panel) =>
    {
        panel.SelectMesh(Meshes(panel)[0]);
        window.HandleEditorKey(Keys.Shift | Keys.D);
        Type(panel, "4");
        panel.FinishRunningTool(keep: true);

        Assert.Equal(3, Meshes(panel).Count);
        Assert.Equal(new Vector3(4f, 0f, 0f), Meshes(panel)[2].Position);
        Assert.Same(Meshes(panel)[2], panel.Picked!.Value.Mesh);

        Menu(window, "mnuUndo");
        Assert.Equal(2, Meshes(panel).Count);
        Assert.False(panel.History!.CanUndo);
    });

    [Fact]
    public void Separate_SplitsOffTheSelectedFaces() => OnWindow((window, panel) =>
    {
        var box = (Mesh)Meshes(panel)[0];
        panel.SelectMesh(box);
        window.HandleEditorKey(Keys.Tab);
        window.HandleEditorKey(Keys.D3);
        window.HandleEditorKey(Keys.Alt | Keys.A);
        Draw(panel);
        panel.EditClick(new Point(200, 150), extend: false, loop: false);
        window.HandleEditorKey(Keys.P);

        Assert.Equal(3, Meshes(panel).Count);
        Assert.Equal(5, box.Model!.Cage.Faces.Length);
        Assert.Single(((Mesh)Meshes(panel)[2]).Model!.Cage.Faces);

        Menu(window, "mnuUndo");
        Assert.Equal(2, Meshes(panel).Count);
        Assert.Equal(6, panel.EditSession?.Cage.Faces.Length ?? EditMeshConverter.FromMesh(box).Faces.Length);
    });

    [Fact]
    public void Hiding_CanBeUndone_AndLetsGoOfTheObject() => OnWindow((window, panel) =>
    {
        var box = Meshes(panel)[0];
        panel.SelectMesh(box);
        window.HandleEditorKey(Keys.H);

        Assert.False(box.Visible);
        Assert.Empty(panel.SelectedMeshes);

        Menu(window, "mnuUndo");
        Assert.True(box.Visible);
        Assert.Same(box, panel.Picked!.Value.Mesh);
    });

    [Fact]
    public void UndoingAMove_SelectsWhatMovedBack() => OnWindow((window, panel) =>
    {
        var (first, second) = (Meshes(panel)[0], Meshes(panel)[1]);
        panel.SelectMesh(first);
        panel.BeginTransform(Core.Gizmos.GizmoMode.Translate);
        Type(panel, "2");
        panel.FinishRunningTool(keep: true);
        panel.SelectMesh(second);

        Menu(window, "mnuUndo");

        Assert.Equal(Vector3.Zero, first.Position);
        Assert.Same(first, panel.Picked!.Value.Mesh);
        Assert.Equal([first], panel.SelectedMeshes);
    });

    [Fact]
    public void UndoingPastEditMode_StepsOutOfIt() => OnWindow((window, panel) =>
    {
        var (first, second) = ((Mesh)Meshes(panel)[0], Meshes(panel)[1]);
        panel.SelectMesh(second);
        panel.BeginTransform(Core.Gizmos.GizmoMode.Translate);
        Type(panel, "2");
        panel.FinishRunningTool(keep: true);

        panel.SelectMesh(first);
        window.HandleEditorKey(Keys.Tab);
        Menu(window, "mnuUndo");

        Assert.Null(panel.EditSession);
        Assert.Same(second, panel.Picked!.Value.Mesh);
    });

    [Fact]
    public void ParallelView_IsTheSameSizeAtThePivot_AndComesBack() => OnWindow((window, panel) =>
    {
        var before = panel.Scene!.Projection;
        var view = panel.Scene.Camera.ViewMatrix;

        Vector2 OnScreen()
        {
            var clip = Vector4.Transform(Vector4.Transform(new Vector4(1f, 1f, 0f, 1f), view), panel.Scene.Projection.ProjectionMatrix(400, 300));
            return new Vector2(clip.X, clip.Y) / clip.W;
        }

        var perspective = OnScreen();
        panel.ToggleParallelView();
        using var frame = Draw(panel);

        Assert.True(panel.Scene.Projection.IsOrthographic);
        Assert.True(Vector2.Distance(perspective, OnScreen()) < 1e-4f);
        Assert.NotEqual(frame.GetPixel(200, 150), frame.GetPixel(5, 295));

        panel.ToggleParallelView();
        Assert.Same(before, panel.Scene.Projection);
    });

    [Fact]
    public void AModifier_ShowsInThePanel_AndSurvivesEditing() => OnWindow((window, panel) =>
    {
        var box = (Mesh)Meshes(panel)[0];
        panel.SelectMesh(box);

        typeof(MainScreen).GetMethod("AddModifier", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(window, [new SubdivisionModifier(1)]);

        Assert.Equal(48, box.Triangles.Length);

        window.HandleEditorKey(Keys.Tab);
        Assert.Equal(6, panel.EditSession!.Cage.Faces.Length);

        window.HandleEditorKey(Keys.D3);
        window.HandleEditorKey(Keys.E);
        Type(panel, "1");
        panel.FinishRunningTool(keep: true);
        Assert.Single(box.Model!.Modifiers);
    });
}
