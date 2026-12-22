using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Import;
using SoftEngine.Core.Geometry.Import.Gltf;
using SoftEngine.Core.Textures;
using System.Numerics;
using System.Xml.Linq;

namespace SoftEngine.Core.Tests.Geometry;

public class ImporterRegressionTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("importtests").FullName;

    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public void Obj_MaterialAndTextureNamesWithSpaces_AreReadWhole()
    {
        File.WriteAllText(Path.Combine(_directory, "m.mtl"), """
            newmtl Red Paint
            Kd 1 0 0
            map_Kd my red map.png
            newmtl Red Brick
            Kd 0 1 0
            map_Kd -s 2 2 2 -bm 0.5 my brick.png
            """);

        var path = Path.Combine(_directory, "m.obj");
        File.WriteAllText(path, """
            mtllib m.mtl
            v 0 0 0
            v 1 0 0
            v 0 1 0
            vt 0 0
            usemtl Red Paint
            f 1/1 2/1 3/1
            usemtl Red Brick
            f 1/1 2/1 3/1
            """);

        var requested = new List<string>();

        var meshes = ObjImporter.Import(path, textureLoader: file =>
        {
            requested.Add(Path.GetFileName(file));
            return null;
        });

        Assert.Equal(2, meshes.Length);
        Assert.Equal(255, meshes[0].Material!.Diffuse.R);
        Assert.Equal(255, meshes[1].Material!.Diffuse.G);
        Assert.Equal(["my red map.png", "my brick.png"], requested);
    }

    private static readonly GltfBuilder Buffers = new GltfBuilder()
        .Floats("pos", 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f)
        .Floats("col", 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f)
        .UShorts("idx", 0, 1, 2)
        .Floats("time", 0f, 1f)
        .Floats("move", 0f, 0f, 0f, 1f, 0f, 0f);

    private const string Views = """
              "accessors": [
                {"bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3"},
                {"bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC3"},
                {"bufferView": 2, "componentType": 5123, "count": 3, "type": "SCALAR"},
                {"bufferView": 3, "componentType": 5126, "count": 2, "type": "SCALAR"},
                {"bufferView": 4, "componentType": 5126, "count": 2, "type": "VEC3"}
              ],
              "bufferViews": [
                {"buffer": 0, "byteOffset": @pos@, "byteLength": @posLength@},
                {"buffer": 0, "byteOffset": @col@, "byteLength": @colLength@},
                {"buffer": 0, "byteOffset": @idx@, "byteLength": @idxLength@},
                {"buffer": 0, "byteOffset": @time@, "byteLength": @timeLength@},
                {"buffer": 0, "byteOffset": @move@, "byteLength": @moveLength@}
              ],
              "buffers": [{"uri": "@BUFFER@", "byteLength": @LENGTH@}]
            """;

    private static ImportedScene Gltf(string body) =>
        GltfImporter.Import(Buffers.Gltf("{ \"asset\": {\"version\": \"2.0\"}," + body + "," + Views + "}"), AppContext.BaseDirectory);

    [Fact]
    public void Gltf_VertexColours_AreMultipliedByTheBaseColourFactor()
    {
        var scene = Gltf("""
              "nodes": [{"mesh": 0}],
              "materials": [{"pbrMetallicRoughness": {"baseColorFactor": [1, 0, 0, 1]}}],
              "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "COLOR_0": 1}, "indices": 2, "material": 0}]}]
            """);

        var color = Assert.Single(scene.Meshes).TriangleColors[0];

        Assert.Equal((255, 0, 0), (color.R, color.G, color.B));
    }

    [Fact]
    public void Gltf_UnnamedAnimatedNode_DoesNotTakeAnotherNodesName()
    {
        var scene = Gltf("""
              "nodes": [{"name": "node1"}, {}],
              "animations": [{
                "samplers": [{"input": 3, "output": 4}],
                "channels": [{"sampler": 0, "target": {"node": 1, "path": "translation"}}]
              }]
            """);

        var channel = Assert.Single(Assert.Single(scene.Clips).Channels);

        Assert.Same(scene.Root.Children[1], scene.Root.Find(channel.TargetName));
    }

    [Fact]
    public void Glb_ChunkLengthNearTheIntegerLimit_IsReportedAsInvalidData()
    {
        var bytes = new byte[28];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), 0x46546C67u);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), 2u);
        BitConverter.TryWriteBytes(bytes.AsSpan(8), 28u);
        BitConverter.TryWriteBytes(bytes.AsSpan(12), (uint)int.MaxValue);
        BitConverter.TryWriteBytes(bytes.AsSpan(16), 0x4E4F534Au);

        Assert.Throws<InvalidDataException>(() => GltfImporter.Import(bytes, AppContext.BaseDirectory));
    }

    [Fact]
    public void Collada_NodesSharingAName_KeepTheirOwnAnimation()
    {
        static string Curve(string id, string x) => $"""
            <animation id="{id}">
              <source id="{id}-in"><float_array id="{id}-ia" count="1">0</float_array></source>
              <source id="{id}-out"><float_array id="{id}-oa" count="3">{x} 0 0</float_array>
                <technique_common><accessor source="#{id}-oa" count="1" stride="3"/></technique_common></source>
              <sampler id="{id}-s">
                <input semantic="INPUT" source="#{id}-in"/><input semantic="OUTPUT" source="#{id}-out"/>
              </sampler>
              <channel source="#{id}-s" target="{id}/translate"/>
            </animation>
            """;

        var scene = ColladaImporter.ImportScene(XDocument.Parse($"""
            <COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
              <library_visual_scenes><visual_scene id="S">
                <node id="left" name="Wheel"/><node id="right" name="Wheel"/>
              </visual_scene></library_visual_scenes>
              <library_animations>{Curve("left", "-1")}{Curve("right", "1")}</library_animations>
            </COLLADA>
            """));

        Assert.Equal(2, Assert.Single(scene.Clips).Channels.Count);
        Assert.Equal("Wheel", scene.Root.Children[0].Name);
        Assert.NotEqual("Wheel", scene.Root.Children[1].Name);
    }

    [Fact]
    public void Collada_PrimitiveWithoutNormals_GetsComputedOnes()
    {
        var scene = ColladaImporter.ImportScene(XDocument.Parse("""
            <COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
              <library_geometries><geometry id="G"><mesh>
                <source id="P"><float_array id="PA" count="18">0 0 0 1 0 0 0 1 0  5 0 0 6 0 0 5 1 0</float_array></source>
                <source id="N"><float_array id="NA" count="3">0 0 1</float_array></source>
                <vertices id="V"><input semantic="POSITION" source="#P"/></vertices>
                <triangles count="1">
                  <input semantic="VERTEX" source="#V" offset="0"/><input semantic="NORMAL" source="#N" offset="1"/>
                  <p>0 0 1 0 2 0</p>
                </triangles>
                <triangles count="1"><input semantic="VERTEX" source="#V" offset="0"/><p>3 4 5</p></triangles>
              </mesh></geometry></library_geometries>
            </COLLADA>
            """));

        var normals = Assert.Single(scene.Meshes).NormVertices;

        Assert.All(normals, normal => Approx.Equal(Vector3.UnitZ, normal));
    }
}
