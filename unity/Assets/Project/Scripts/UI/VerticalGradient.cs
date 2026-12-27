using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Graphic))]
public class VerticalGradient : BaseMeshEffect
{
    public Color top = Color.white;
    public Color bottom = Color.white;

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive()) return;

        var rect = graphic.rectTransform.rect;
        var vertex = new UIVertex();
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            vertex.color *= Color.Lerp(bottom, top, Mathf.InverseLerp(rect.yMin, rect.yMax, vertex.position.y));
            mesh.SetUIVertex(vertex, i);
        }
    }
}
