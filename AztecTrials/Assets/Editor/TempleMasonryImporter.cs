using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

[ScriptedImporter(3,"templestone",220)]
public sealed class TempleMasonryImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext ctx)
    {
        var dir = Path.GetDirectoryName(ctx.assetPath).Replace('\\','/') + "/";
        var shaderPath = dir + "Weathered temple.shader";
        var atlasPath = dir + "Temple stone finishes.jpg";
        ctx.DependsOnSourceAsset(shaderPath);
        ctx.DependsOnSourceAsset(atlasPath);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasPath);
        if (!shader || !atlas) throw new InvalidDataException("Missing temple stone finish.");
        var material = new Material(shader) {name="Weathered canyon sandstone",mainTexture=atlas};
        const string cliffPath = EscarpmentImporter.Folder + "Weathered limestone.png";
        ctx.DependsOnArtifact(cliffPath);
        material.SetTexture("_Mineral", AssetDatabase.LoadAssetAtPath<Texture2D>(cliffPath));
        ctx.AddObjectToAsset("finish",material);
        using(var data=new BinaryReader(File.OpenRead(ctx.assetPath)))
        {
            if(data.ReadUInt32()!=0x31504D54)throw new InvalidDataException("Unexpected temple bake.");
            for(int lod=0;lod<2;lod++)
            {
                var mesh=ReadMesh(data,lod==0?"Weathered terraces":"Distant terraces");
                ctx.AddObjectToAsset(lod==0?"exterior":"distant",mesh);
                if(lod==0)ctx.SetMainObject(mesh);
            }
            if(data.BaseStream.Position!=data.BaseStream.Length)throw new InvalidDataException("Unexpected trailing temple data.");
        }
    }

    internal static Mesh ReadMesh(BinaryReader f,string name)
    {
        int n=f.ReadInt32(), count=f.ReadInt32();
        if(n<3 || n>65535 || count<3 || count%3!=0)throw new InvalidDataException(name);
        var v=new Vector3[n];var uv=new Vector2[n];var finish=new List<Vector4>(n);var color=new Color32[n];
        for(int i=0;i<n;i++)
        {
            v[i]=new Vector3(f.ReadSingle(),f.ReadSingle(),f.ReadSingle());
            uv[i]=new Vector2(f.ReadSingle(),f.ReadSingle());
            finish.Add(new Vector4(f.ReadSingle(),f.ReadSingle(),f.ReadSingle(),f.ReadSingle()));
        }
        for(int i=0;i<n;i++)
        {
            var original = new Color32(f.ReadByte(),f.ReadByte(),f.ReadByte(),255);
            color[i] = CanyonEveningBake.Sandstone(v[i], finish[i], original);
        }
        var indices=new int[count];
        for(int i=0;i<count;i++){indices[i]=f.ReadUInt16();if(indices[i]>=n)throw new InvalidDataException("Invalid temple vertex.");}
        var mesh=new Mesh{name=name,vertices=v,uv=uv,colors32=color,triangles=indices};
        mesh.SetUVs(2,finish);mesh.RecalculateNormals();mesh.RecalculateBounds();
        return mesh;
    }
}
