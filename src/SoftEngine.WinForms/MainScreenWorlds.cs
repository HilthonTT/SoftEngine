using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Import;
using SoftEngine.Core.Scenes.Projections;
using SoftEngine.WinForms.Cameras;
using SoftEngine.WinForms.Demos;
using SoftEngine.WinForms.Dialogs;
using SoftEngine.WinForms.Interop;
using System.Numerics;

namespace SoftEngine.WinForms;

public sealed partial class MainScreen
{
    private static readonly DemoEntry[] Demos =
        [.. DemoCatalog.All.Select(demo => new DemoEntry(demo.Display, demo.Id))];

    private void CenterLoadingProgress() =>
        prgLoading.Location = new Point(
            (lblLoading.ClientSize.Width - prgLoading.Width) / 2,
            lblLoading.ClientSize.Height / 2 + 40);

    // What is being shown is only recorded once the load has succeeded. A load refused because
    // another is running, or one that fails, must leave the scene file, the screenshot name and
    // the recent-files list describing the world still on screen.
    private Task<bool> PrepareWorldAsync(string id)
    {
        string label = Demos.FirstOrDefault(demo => demo.Id == id)?.Display ?? id;

        return PrepareWorldCoreAsync(progress => DemoCatalog.Build(id, progress), label, () =>
        {
            _currentDemoId = id;
            _modelPath = null;
        });
    }

    private Task<bool> PrepareWorldFromFileAsync(string path)
    {
        return PrepareWorldCoreAsync(progress => DemoCatalog.BuildWorldFromFile(path, progress), Path.GetFileName(path), () =>
        {
            _currentDemoId = string.Empty;
            _modelPath = path;

            RememberRecentFile(path);
        });
    }

    private bool _loading;

    /// <summary>The world's meshes as they were loaded, which is what a saved scene counts from.</summary>
    private IReadOnlyList<IMesh> _loadedMeshes = [];

    /// <returns>Whether the world on screen is now the one asked for.</returns>
    private async Task<bool> PrepareWorldCoreAsync(Func<IProgress<float>?, WorldSetup> build, string label, Action loaded)
    {
        if (_loading)
        {
            return false;
        }

        _loading = true;

        btnLoadModel.Enabled = false;
        mnuLoadModel.Enabled = false;
        mnuOpenModel.Enabled = false;
        mnuOpenScene.Enabled = false;
        prgLoading.Value = 0;
        lblLoading.Visible = true;
        lblLoading.BringToFront();
        UseWaitCursor = true;

        try
        {
            var progress = new Progress<float>(f =>
                prgLoading.Value = Math.Clamp((int)(f * prgLoading.Maximum), 0, prgLoading.Maximum));

            var setup = await Task.Run(() => build(progress));

            LeaveEditMode();
            panel3D1.LeaveParallelView();

            if (panel3D1.Scene?.Camera is ArcBallCamera arcBall)
            {
                arcBall.Rotation = setup.CameraRotation;
            }
            panel3D1.Scene?.Camera.Position = setup.CameraPosition;

            panel3D1.ReferenceDistance = setup.CameraPosition.Length();

            ApplyFog();
            ApplyShadows();

            ApplySky(setup.World);

            ApplyAmbientOcclusion();
            ApplyReflections();

            ApplySnapScale();

            _history.Clear();

            panel3D1.Scene?.Projection = setup.Projection ?? DemoCatalog.ProjectionFor(setup);

            panel3D1.ClearPick();

            panel3D1.Scene?.World = setup.World;
            _loadedMeshes = [.. setup.World.Meshes];

            loaded();

            ClearBakedLight();

            panel3D1.RendererSettings.SkeletonTickSize = setup.SkeletonTickSize;

            panel3D1.SyncAnimationTimer();

            lblCurrentModel.Text = label;

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to load '{label}': {ex.Message}", "Load error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);

            return false;
        }
        finally
        {
            UseWaitCursor = false;
            lblLoading.Visible = false;
            btnLoadModel.Enabled = true;
            mnuLoadModel.Enabled = true;
            mnuOpenModel.Enabled = true;
            mnuOpenScene.Enabled = true;

            _loading = false;

            panel3D1.ClearSelectedPixel();
            panel3D1.Invalidate();
        }
    }
}
