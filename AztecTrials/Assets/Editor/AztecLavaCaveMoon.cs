using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The aperture, shafts, foliage and vertex bake all use the same world-space moon.
internal static partial class AztecLavaCave
{
    internal const float MoonlightIntensity = .75f;
    internal static readonly Vector3 MoonDir = new Vector3(-.2240643f, .5685439f, .7915510f).normalized;
    static readonly Vector3 SkyRight = Vector3.Cross(Vector3.up, MoonDir).normalized;
    static readonly Vector3 SkyUp = Vector3.Cross(MoonDir, SkyRight);

    readonly struct LandingPatch
    {
        public readonly Vector3 aperture;
        public readonly float width, depth, intensity;
        public LandingPatch(float x, float z, float width, float depth, float intensity)
        {
            aperture = AztecLavaCaveStone.Eye + new Vector3(x, 0, z);
            this.width = width; this.depth = depth; this.intensity = intensity;
        }
    }

    // Gaps in the north fringe. The ray from each gap meets the long second landing.
    static readonly LandingPatch[] LandingPatches = {
        new LandingPatch(2.10f, 6.74f, 3.65f, 2.18f, .70f),
        new LandingPatch(-1.59f, 5.36f, 2.68f, 1.78f, .51f),
        new LandingPatch(-4.36f, 6.16f, 2.10f, 1.45f, .34f)
    };

    internal static float MoonPool(Vector3 p)
    {
        if (p.y > -14 || p.y < -34 || Mathf.Abs(p.x-250)>17 || Mathf.Abs(p.z-3209)>12) return 0;
        float sum=0;
        foreach (var shaft in LandingPatches)
        {
            var delta=p-shaft.aperture;
            float u=Vector3.Dot(delta,SkyRight)/shaft.width;
            float v=Vector3.Dot(delta,SkyUp)/shaft.depth;
            float d=u*u+v*v;
            if (d<35) sum+=shaft.intensity*(Mathf.Exp(-.75f*d)+.25f*Mathf.Exp(-.19f*d));
        }
        float dapple=Mathf.PerlinNoise(p.x*.71f,p.z*.94f);
        return Mathf.Min(sum,1.2f)*(.74f+.41f*dapple);
    }

    static Material MoonMaterial(string name, string shaderName, Material original=null)
    {
        var shader=Shader.Find(shaderName);
        if (!shader) throw new InvalidOperationException("Missing shader "+shaderName);
        string file=Folder+name+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(file);
        if (!mat) { mat=new Material(shader); AssetDatabase.CreateAsset(mat,file); }
        if (mat.shader!=shader) mat.shader=shader;
        if (original)
        {
            mat.CopyPropertiesFromMaterial(original);
            mat.DisableKeyword("EVENING_CANOPY");
            if (mat.HasProperty("_EveningCanopy")) mat.SetTexture("_EveningCanopy", null);
            mat.enableInstancing=original.enableInstancing;
            mat.SetVector("_LightDir",MoonDir);
            mat.SetColor("_Color",new Color(.64f,.73f,.98f));
            mat.SetColor("_LightColor",new Color(.66f,.83f,1f));
            mat.SetColor("_SkyColor",new Color(.55f,.68f,.89f));
            mat.SetColor("_GroundColor",new Color(.19f,.20f,.27f));
        }
        else
        {
            mat.SetVector("_SkyRight",SkyRight);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Mesh SkyShell()
    {
        const int sides=16;
        var vertices=new List<Vector3>(3*sides+1);
        var indices=new List<int>(sides*15);
        foreach (var ring in new[]{new Vector3(66,-6,49),new Vector3(69,23,51),new Vector3(50,35,38)})
            for(int i=0;i<sides;i++)
            {
                float a=i*(2*Mathf.PI/sides);
                vertices.Add(new Vector3(Mathf.Cos(a)*ring.x,ring.y,Mathf.Sin(a)*ring.z));
            }
        int top=vertices.Count;vertices.Add(Vector3.up*43);
        for(int i=0;i<sides;i++)
        {
            int next=(i+1)%sides;
            for(int row=0;row<2;row++)
            {
                int a=row*sides+i,b=row*sides+next;
                indices.Add(a);indices.Add(b);indices.Add(a+sides);
                indices.Add(b);indices.Add(b+sides);indices.Add(a+sides);
            }
            indices.Add(2*sides+i);indices.Add(2*sides+next);indices.Add(top);
        }
        var mesh=new Mesh{name="Cenote sky shell"};
        mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh Airlight(MeshCollider cave, Vector3 origin)
    {
        foreach (var shaft in LandingPatches)
        {
            var ray=new Ray(shaft.aperture-MoonDir*.1f,-MoonDir);
            if (!cave.Raycast(ray,out var ground,85) || ground.normal.y<.52f ||
                ground.point.y< -34 || ground.point.y> -17 || ground.point.z>3220 || ground.point.z<3200)
                throw new InvalidOperationException("Moonbeam misses the second landing at "+shaft.aperture);
            var opening=shaft.aperture+MoonDir*(3.65f/MoonDir.y);
            if (cave.Raycast(new Ray(ground.point+MoonDir*.25f,MoonDir),out _,Vector3.Distance(ground.point,opening)))
                throw new InvalidOperationException("Cave roof blocks the moon above "+ground.point);
        }
        var vertices=new List<Vector3>();var uv=new List<Vector2>();
        var sections=new List<Vector4>();var indices=new List<int>();
        var random=new System.Random(23891);
        float Between(float low,float high)=>Mathf.Lerp(low,high,(float)random.NextDouble());
        var centre=AztecLavaCaveStone.Eye;
        // Sample three depths across the entire irregular opening. Their centres shear
        // along the lunar direction and their folds vary in height. Actual rock clips each
        // layer independently, including the near lip seen from the jumps.
        const int sides=28,rings=5;
        float[] levels={-1.4f,-6.1f,-11.1f};
        float[] strengths={.75f,.72f,.49f};
        float Transmission(Vector3 aperture,Vector3 sample)
        {
            float distance=(4.6f-sample.y)/MoonDir.y;
            if(cave.Raycast(new Ray(sample+MoonDir*.05f,MoonDir),out _,distance))return 0;
            float x=aperture.x-centre.x,z=aperture.z-centre.z;
            // Broad breaks between the crowns give distinct bands of cool and clear air.
            float crown=Mathf.PerlinNoise(2.4f+.048f*x+.017f*z,7.8f+.059f*z);
            float openings=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.33f,.67f,crown));
            return Mathf.Lerp(.18f,1,openings);
        }
        for(int layer=0;layer<levels.Length;layer++)
        {
            int first=vertices.Count;
            int Point(float r,float angle)
            {
                var radial=AztecLavaCaveStone.Radial(angle)*r;
                // A slight irregular edge follows the scalloping at the skylight.
                radial*=1+.041f*Mathf.Sin(3*angle+.7f)+.024f*Mathf.Cos(5*angle);
                var aperture=centre+radial;
                float y=levels[layer]+1.20f*Mathf.Sin(.095f*radial.x+.077f*radial.z+.9f*layer)
                    +.64f*Mathf.Cos(.163f*radial.z-.061f*radial.x-1.4f*layer);
                var p=aperture+MoonDir*(y/MoonDir.y);
                float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,1,r));
                vertices.Add(p-origin);uv.Add(Vector2.zero);
                sections.Add(new Vector4(0,0,MoonlightIntensity*strengths[layer]*fade*Transmission(aperture,p),0));
                return vertices.Count-1;
            }
            Point(0,0);
            for(int ring=1;ring<=rings;ring++)
            for(int i=0;i<sides;i++)Point((float)ring/rings,(i+.19f*layer)*2*Mathf.PI/sides);
            for(int i=0;i<sides;i++)
            {
                int next=(i+1)%sides;
                indices.Add(first);indices.Add(first+1+next);indices.Add(first+1+i);
                for(int ring=1;ring<rings;ring++)
                {
                    int a=first+1+(ring-1)*sides+i,b=first+1+(ring-1)*sides+next;
                    indices.Add(a);indices.Add(b);indices.Add(a+sides);
                    indices.Add(b);indices.Add(b+sides);indices.Add(a+sides);
                }
            }
        }
        // A sparse population of suspended ash glints in the open parts of the light.
        for(int j=0;j<34;j++)
        {
            float a=Between(0,2*Mathf.PI);
            var aperture=centre+AztecLavaCaveStone.Radial(a)*(.84f*Mathf.Sqrt(Between(0,1)));
            var world=aperture+MoonDir*(Between(-10.9f,-1.1f)/MoonDir.y);
            float light=Transmission(aperture,world);
            if(light<=0)continue;
            int k=vertices.Count;
            var p=world-origin;
            var data=new Vector4(Between(.025f,.053f),Between(.050f,.079f),
                MoonlightIntensity*Between(.36f,.72f)*light,1+Between(0,1));
            for(int corner=0;corner<4;corner++)
            {
                vertices.Add(p);sections.Add(data);
                uv.Add(new Vector2((corner&1)==0?-1:1,corner<2?-1:1));
            }
            indices.Add(k);indices.Add(k+2);indices.Add(k+1);
            indices.Add(k+1);indices.Add(k+2);indices.Add(k+3);
        }
        var mesh=new Mesh{name="Cenote moon shafts"};
        mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetUVs(1,sections);mesh.SetTriangles(indices,0);
        var bounds=mesh.bounds;bounds.Expand(3);mesh.bounds=bounds;
        return mesh;
    }

    // A tiny repeatable density field. Red carries folds of steam, green the sparse
    // suspended particles. The shader moves both through a fixed pool of light.
    static Texture2D VapourDensity()
    {
        const string path=Folder+"Cenote rising vapour.asset";
        const int size=128;
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!texture)
        {
            texture=new Texture2D(size,size,TextureFormat.RG16,true,true){name="Cenote rising vapour"};
            AssetDatabase.CreateAsset(texture,path);
        }
        float Noise(float u,float v,int xCells,int yCells,int seed)
        {
            float x=Mathf.Repeat(u,1)*xCells,y=Mathf.Repeat(v,1)*yCells;
            int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);
            float fx=Mathf.SmoothStep(0,1,x-ix),fy=Mathf.SmoothStep(0,1,y-iy);
            float Corner(int i,int j)
            {
                uint n=unchecked((uint)((i%xCells)*374761393+(j%yCells)*668265263+seed));
                n=unchecked((n^(n>>13))*1274126177u);
                return ((n^(n>>16))&65535)/65535f;
            }
            return Mathf.Lerp(Mathf.Lerp(Corner(ix,iy),Corner(ix+1,iy),fx),
                Mathf.Lerp(Corner(ix,iy+1),Corner(ix+1,iy+1),fx),fy);
        }
        var rg=new byte[size*size*2];
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            float u=(x+.5f)/size,v=(y+.5f)/size;
            float wx=u+.21f*(Noise(u,v,3,3,6491)-.5f),wy=v+.23f*(Noise(u,v,3,4,32411)-.5f);
            float fold=1-Mathf.Abs(2*Noise(wx,wy,6,4,8741)-1);
            float billow=.56f*Noise(wx,wy,4,4,8311)+.28f*Noise(wx,wy,8,6,4621)+.16f*Noise(wx,wy,15,13,2371);
            int index=(y*size+x)*2;
            rg[index]=(byte)Mathf.RoundToInt(255*Mathf.Clamp01((billow-.21f)*1.64f+.22f*(fold*fold*fold-.38f)));
            rg[index+1]=(byte)Mathf.RoundToInt(255*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.84f,.98f,Noise(u,v,29,31,5759))));
        }
        texture.SetPixelData(rg,0);
        texture.wrapMode=TextureWrapMode.Repeat;texture.filterMode=FilterMode.Trilinear;texture.anisoLevel=1;
        texture.Apply(true);EditorUtility.SetDirty(texture);
        return texture;
    }

    static void Moonlight(Transform grove,MeshCollider cave)
    {
        const string file=Folder+"Cenote night sky.png";
        var importer=AssetImporter.GetAtPath(file) as TextureImporter;
        if (!importer) throw new InvalidOperationException("Missing night sky at "+file);
        var android=importer.GetPlatformTextureSettings("Android");
        if (importer.maxTextureSize!=1024 || importer.wrapMode!=TextureWrapMode.Clamp || !importer.mipmapEnabled ||
            !importer.sRGBTexture || importer.alphaSource!=TextureImporterAlphaSource.None || importer.isReadable ||
            !android.overridden || android.format!=TextureImporterFormat.ASTC_6x6 || android.maxTextureSize!=1024)
        {
            importer.maxTextureSize=1024;importer.wrapMode=TextureWrapMode.Clamp;importer.mipmapEnabled=true;
            importer.sRGBTexture=true;importer.alphaSource=TextureImporterAlphaSource.None;importer.isReadable=false;
            android.overridden=true;android.format=TextureImporterFormat.ASTC_6x6;android.maxTextureSize=1024;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
        var sky=MoonMaterial("Cenote moonlit sky","Aztec/Cenote night sky");
        var horizontal=Vector3.ProjectOnPlane(MoonDir,Vector3.up);
        var azimuth=horizontal.normalized;
        sky.SetVector("_SkyHorizon",new Vector4(azimuth.x,0,azimuth.z,horizontal.magnitude/(1+MoonDir.y)));
        sky.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(file);
        Install(Child(grove,"Night above the opening"),Save(SkyShell()),sky,false);
        var rays=MoonMaterial("Cenote moonlight in air","Aztec/Cenote moonbeams");
        rays.SetTexture("_DensityTex",VapourDensity());
        var beam=Child(grove,"Moonlight on second ledge");
        Install(beam,Save(Airlight(cave,beam.position)),rays,false);
    }
}

internal sealed partial class AztecLavaCaveStone
{
    // The ledge is a coarse, driveable plane. Small coplanar faces can hold a dappled
    // vertex bake without adding a projected decal, a second floor, or bumps under a wheel.
    static List<int> RefineMoonPool(List<Vector3> pos,List<Vector3> tex,List<Vector3> normals,List<float> tones,List<int> triangles)
    {
        var centre=new Vector3(250,-25,3209);
        var metric=new Vector3(.10f,.24f,.145f);
        var mids=new Dictionary<(int,int),int>();
        var output=new List<int>(triangles.Count+2000);
        float Edge(int i,int j)
        {
            var a=Vector3.Scale(pos[i]-centre,metric);var d=Vector3.Scale(pos[j]-pos[i],metric);
            float t=Mathf.Clamp01(-Vector3.Dot(a,d)/Mathf.Max(1e-8f,d.sqrMagnitude));
            float radius=(a+t*d).magnitude;
            if(radius>=1.35f)return 0;
            float limit=Mathf.Lerp(.64f,3.5f,Smooth(.60f,1.35f,radius));
            float length=(pos[j]-pos[i]).sqrMagnitude;
            return length>limit*limit?length:0;
        }
        int Half(int a,int b)
        {
            var key=a<b?(a,b):(b,a);
            if(mids.TryGetValue(key,out int i))return i;
            i=pos.Count;mids.Add(key,i);
            pos.Add((pos[a]+pos[b])*.5f);tex.Add((tex[a]+tex[b])*.5f);
            normals.Add((normals[a]+normals[b]).normalized);tones.Add((tones[a]+tones[b])*.5f);
            return i;
        }
        void Divide(int a,int b,int c)
        {
            float ab=Edge(a,b),bc=Edge(b,c),ca=Edge(c,a);
            float longest=Mathf.Max(ab,Mathf.Max(bc,ca));
            if(longest==0){output.Add(a);output.Add(b);output.Add(c);return;}
            if(ab==longest){int m=Half(a,b);Divide(a,m,c);Divide(m,b,c);}
            else if(bc==longest){int m=Half(b,c);Divide(b,m,a);Divide(m,c,a);}
            else{int m=Half(c,a);Divide(c,m,b);Divide(m,a,b);}
        }
        for(int i=0;i<triangles.Count;i+=3)Divide(triangles[i],triangles[i+1],triangles[i+2]);
        return output;
    }
}

