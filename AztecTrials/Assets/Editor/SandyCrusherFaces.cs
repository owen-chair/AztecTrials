using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Metre-space tooling for the five sandstone rams. All carving is recessed inside
// the existing box collider, including on the top of the long rising floor slab.
internal sealed partial class SandyPassageStone
{
    sealed class RamFace
    {
        readonly SandyPassageLight bake;
        readonly Vector3 centre,stroke;
        readonly Quaternion rotation;
        readonly Batch mesh;
        readonly bool distant;
        Vector3 horizontal,vertical,normal,origin;
        float grainScale=.26f;
        bool stamp;
        struct Ring
        {
            internal Vector2[] shape;
            internal float depth,tone;
            internal Ring(Vector2[] shape,float depth,float tone){this.shape=shape;this.depth=depth;this.tone=tone;}
        }

        internal RamFace(SandyPassageLight bake,Vector3 centre,Quaternion rotation,Vector3 stroke,Batch mesh,bool distant)
        {this.bake=bake;this.centre=centre;this.rotation=rotation;this.stroke=stroke;this.mesh=mesh;this.distant=distant;}

        int Sample(Vector3 p,Vector3 n,float tone)
        {
            var w=centre+rotation*p;var facing=rotation*n;
            var a=bake.Sample(w,facing);var b=bake.Sample(w+stroke*.25f,facing);
            var c=bake.Sample(w+stroke*.50f,facing);var d=bake.Sample(w+stroke*.75f,facing);var e=bake.Sample(w+stroke,facing);
            var dPos=p-origin;
            var uv=new Vector2(Vector3.Dot(dPos,horizontal),Vector3.Dot(dPos,vertical))*grainScale+Vector2.one*.5f;
            return mesh.Vertex(w,uv,new Vector2(stamp?1:0,a.y),new Color((a.x+b.x+c.x+d.x+e.x)*.2f,.83f*tone,0,1),
                new Vector2(b.y,c.y),new Vector2(d.y,e.y));
        }
        void Facet(Vector3 a,Vector3 b,Vector3 c,Vector3 towards,float tone)
        {
            var cross=Vector3.Cross(b-a,c-a);
            if(cross.sqrMagnitude<1e-10f)return;
            if(Vector3.Dot(cross,towards)<0){var tmp=b;b=c;c=tmp;cross=-cross;}
            Triangle(a,b,c,cross.normalized,tone,0);
        }
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Vector3 n,float tone,int depth)
        {
            float ab=(a-b).sqrMagnitude,bc=(b-c).sqrMagnitude,ca=(c-a).sqrMagnitude;
            if(depth<9 && Mathf.Max(ab,bc,ca)>(distant?10.24f:2.56f))
            {
                if(bc>=ab && bc>=ca){var m=(b+c)*.5f;Triangle(b,m,a,n,tone,depth+1);Triangle(m,c,a,n,tone,depth+1);}
                else if(ca>=ab){var m=(c+a)*.5f;Triangle(c,m,b,n,tone,depth+1);Triangle(m,a,b,n,tone,depth+1);}
                else{var m=(a+b)*.5f;Triangle(a,m,c,n,tone,depth+1);Triangle(m,b,c,n,tone,depth+1);}
                return;
            }
            mesh.Tri(Sample(a,n,tone),Sample(b,n,tone),Sample(c,n,tone));
        }
        void Strip(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float tone,Vector3 facing)
        {
            var cross=Vector3.Cross(b-a,c-a)+Vector3.Cross(c-a,d-a);
            if(cross.sqrMagnitude<1e-11f)return;
            bool reverse=Vector3.Dot(cross,facing)<0;
            var n=(reverse?-cross:cross).normalized;
            // Subdivide along the edge of a narrow cut, never recursively across its tiny width.
            float spacing=distant?3.25f:1.50f;
            int cols=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector3.Distance(a,b),Vector3.Distance(d,c))/spacing));
            int rows=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector3.Distance(a,d),Vector3.Distance(b,c))/spacing));
            var previous=new int[cols+1];var current=new int[cols+1];
            for(int j=0;j<=rows;j++)
            {
                var left=Vector3.Lerp(a,d,j/(float)rows);var right=Vector3.Lerp(b,c,j/(float)rows);
                for(int i=0;i<=cols;i++)
                {
                    current[i]=Sample(Vector3.Lerp(left,right,i/(float)cols),n,tone);
                    if(j==0||i==0)continue;
                    int x=previous[i-1],y=previous[i],z=current[i],w=current[i-1];
                    if(reverse){mesh.Tri(x,z,y);mesh.Tri(x,w,z);}else{mesh.Tri(x,y,z);mesh.Tri(x,z,w);}
                }
                var swap=previous;previous=current;current=swap;
            }
        }
        static Vector2[] Frame(float w,float h,float clip)
        {
            return new[]{new Vector2(w,h-clip),new Vector2(w-clip,h),new Vector2(-w+clip,h),new Vector2(-w,h-clip),
                new Vector2(-w,-h+clip),new Vector2(-w+clip,-h),new Vector2(w-clip,-h),new Vector2(w,-h+clip)};
        }
        static readonly Vector2[] Quarter={
            new Vector2(1,0),new Vector2(.80f,.20f),new Vector2(.62f,.20f),
            new Vector2(.62f,.43f),new Vector2(.43f,.43f),new Vector2(.43f,.62f),
            new Vector2(.20f,.62f),new Vector2(.20f,.80f)
        };
        internal static Vector2[] Seal(float size)
        {
            var p=new Vector2[Quarter.Length*4];
            for(int i=0;i<p.Length;i++)
            {
                var v=Quarter[i%Quarter.Length];
                for(int k=0;k<i/Quarter.Length;k++)v=new Vector2(-v.y,v.x);
                p[i]=v*size;
            }
            return p;
        }
        static Vector2[] Diamond(float r)=>new[]{Vector2.right*r,Vector2.up*r,Vector2.left*r,Vector2.down*r};
        static float Cross2(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
        static Vector2 AtAngle(Vector2[] ring,Vector2 dir)
        {
            float best=float.MaxValue;
            for(int i=0;i<ring.Length;i++)
            {
                var a=ring[i];var edge=ring[(i+1)%ring.Length]-a;float det=Cross2(dir,edge);
                if(Mathf.Abs(det)<1e-7f)continue;
                float t=Cross2(a,edge)/det,along=Cross2(a,dir)/det;
                if(t>0 && along>=-.0001f && along<=1.0001f)best=Mathf.Min(best,t);
            }
            if(best==float.MaxValue)throw new InvalidOperationException("Open crusher carving contour.");
            return dir*best;
        }
        Vector3 Position(Vector2 p,float depth)=>origin+horizontal*p.x+vertical*p.y-normal*depth;
        void Panel(float w,float h)
        {
            float r=Mathf.Min(w,h)*.47f;
            float patch=r*1.18f;grainScale=.5f/patch;
            var rings=new List<Ring>{new Ring(Frame(w,h,0),0,.99f),new Ring(Frame(w-.16f,h-.16f,.25f),0,.99f)};
            if(!distant)rings.Add(new Ring(Frame(w-.203f,h-.203f,.22f),.046f,.68f));
            rings.Add(new Ring(Frame(w-.277f,h-.277f,.19f),.046f,.64f));
            rings.Add(new Ring(Frame(w-.315f,h-.315f,.17f),.012f,.97f));
            if(distant)rings.Add(new Ring(Frame(patch,patch,0),.012f,.97f));
            else
            {
                rings.Add(new Ring(Seal(r),.012f,.97f));
                rings.Add(new Ring(Seal(r-.053f),.075f,.59f));
                rings.Add(new Ring(Seal(r-.108f),.075f,.64f));
                rings.Add(new Ring(Seal(r-.15f),.022f,.95f));
                rings.Add(new Ring(Diamond(r*.43f),.022f,.95f));
                rings.Add(new Ring(Diamond(r*.30f),.085f,.71f));
            }


            Vector3 P(Ring ring,int i)=>Position(ring.shape[i],ring.depth);
            for(int k=1;k<rings.Count;k++)
            {
                var outer=rings[k-1];var inner=rings[k];
                if(outer.shape.Length==inner.shape.Length)
                {
                    for(int i=0;i<outer.shape.Length;i++)
                    {
                        int j=(i+1)%outer.shape.Length;
                        Strip(P(outer,i),P(outer,j),P(inner,j),P(inner,i),inner.tone,normal);
                    }
                    continue;
                }
                // Subdivide only the flat field joining two different contour shapes.
                var directions=new SortedSet<int>();
                foreach(var poly in new[]{outer,inner})foreach(var v in poly.shape)
                    directions.Add(Mathf.RoundToInt(Mathf.Atan2(v.y,v.x)*200000f));
                var rays=new List<Vector2>();
                foreach(int angle in directions)rays.Add(new Vector2(Mathf.Cos(angle/200000f),Mathf.Sin(angle/200000f)));
                for(int i=0;i<rays.Count;i++)
                {
                    int j=(i+1)%rays.Count;
                    var a=Position(AtAngle(outer.shape,rays[i]),outer.depth);
                    var b=Position(AtAngle(outer.shape,rays[j]),outer.depth);
                    var c=Position(AtAngle(inner.shape,rays[j]),inner.depth);
                    var d=Position(AtAngle(inner.shape,rays[i]),inner.depth);
                    Strip(a,b,c,d,inner.tone,normal);
                }
            }
            if(distant)
            {
                stamp=true;
                Strip(Position(new Vector2(-patch,-patch),.012f),Position(new Vector2(patch,-patch),.012f),
                    Position(new Vector2(patch,patch),.012f),Position(new Vector2(-patch,patch),.012f),.97f,normal);
                stamp=false;
                return;
            }
            var final=rings[rings.Count-1];
            for(int i=0;i<final.shape.Length;i++)
                Facet(P(final,i),P(final,(i+1)%final.shape.Length),origin-normal*final.depth,normal,.78f);
        }
        internal void Build(Vector3 half)
        {
            const float bevel=.12f;
            var axes=new[]{Vector3.right,Vector3.up,Vector3.forward};
            var inset=half-Vector3.one*bevel;
            for(int axis=0;axis<3;axis++)for(int sign=-1;sign<=1;sign+=2)
            {
                int a=(axis+1)%3,b=(axis+2)%3;
                normal=axes[axis]*sign;horizontal=axes[a];vertical=axes[b]*sign;
                float w=inset[a],h=inset[b];
                int nx=Mathf.Max(1,Mathf.RoundToInt(2*w/8.6f)),ny=Mathf.Max(1,Mathf.RoundToInt(2*h/8.6f));
                for(int x=0;x<nx;x++)for(int y=0;y<ny;y++)
                {
                    origin=normal*half[axis]+horizontal*(-w+(2*x+1)*w/nx)+vertical*(-h+(2*y+1)*h/ny);
                    Panel(w/nx,h/ny);
                }
            }
            for(int k=0;k<3;k++)for(int sa=-1;sa<=1;sa+=2)for(int sb=-1;sb<=1;sb+=2)
            {
                int a=(k+1)%3,b=(k+2)%3;
                Vector3 na=axes[a]*sa,nb=axes[b]*sb;
                var lo=na*inset[a]+nb*inset[b]-axes[k]*inset[k];
                var hi=lo+axes[k]*2*inset[k];
                horizontal=axes[k];vertical=(na-nb).normalized;
                origin=Vector3.zero;grainScale=.26f;
                Strip(lo+na*bevel,hi+na*bevel,hi+nb*bevel,lo+nb*bevel,.91f,na+nb);
            }
            for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)for(int k=-1;k<=1;k+=2)
            {
                var sign=new Vector3(i,j,k);var p=Vector3.Scale(sign,inset);
                Facet(p+Vector3.right*i*bevel,p+Vector3.up*j*bevel,p+Vector3.forward*k*bevel,sign,.91f);
            }
        }
    }
    // A second tile in the same small grain texture carries the far carving.
    // It is sampled in the existing draw, with the same five torch samples as the close stone.
    internal static Texture2D CrusherGrain(Texture source)
    {
        const int Tile=256,Pad=2;
        string path=AztecSandyTunnels.Folder+"/Ram sandstone and seal.png";
        var grain=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        var atlas=new Texture2D(2*Tile,Tile,TextureFormat.RGB24,false,true);
        try
        {
            if(!grain.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(source))))
                throw new InvalidOperationException("Could not read the sandstone grain.");
            var colours=new Color32[2*Tile*Tile];
            var seal=RamFace.Seal(1);
            for(int y=0;y<Tile;y++)for(int x=0;x<Tile;x++)
            {
                float u=Mathf.Repeat((x+.5f-Pad)/(Tile-2*Pad),1);
                float v=Mathf.Repeat((y+.5f-Pad)/(Tile-2*Pad),1);
                var stone=grain.GetPixelBilinear(.50390625f+.4921875f*u,.00390625f+.4921875f*v);
                var p=new Vector2(u-.5f,v-.5f)*2.36f;
                bool inside=false;float closest=float.MaxValue,slope=0;
                for(int i=0;i<seal.Length;i++)
                {
                    var a=seal[i];var b=seal[(i+1)%seal.Length];var edge=b-a;
                    var foot=a+edge*Mathf.Clamp01(Vector2.Dot(p-a,edge)/edge.sqrMagnitude);
                    float d=(p-foot).sqrMagnitude;
                    if(d<closest){closest=d;slope=Vector2.Dot(new Vector2(edge.y,-edge.x).normalized,new Vector2(-.6f,.8f));}
                    if((a.y>p.y)!=(b.y>p.y) && p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x)inside=!inside;
                }
                float depth=(inside?1:-1)*Mathf.Sqrt(closest);
                float Groove(float a,float b,float value)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,value));
                float cut=Groove(-.007f,.040f,depth)*(1-Groove(.093f,.145f,depth));
                float diamond=Mathf.Abs(p.x)+Mathf.Abs(p.y);
                float inset=1-Groove(.30f,.44f,diamond);
                float finish=1-cut*(.38f+.13f*slope)-inset*.25f;
                int offset=y*Tile*2+x;
                colours[offset]=stone;colours[offset+Tile]=stone*finish;
            }
            atlas.SetPixels32(colours);atlas.Apply();var bytes=atlas.EncodeToPNG();
            if(!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(bytes))
            {
                File.WriteAllBytes(path,bytes);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(grain);UnityEngine.Object.DestroyImmediate(atlas);}
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        if(importer.sRGBTexture||importer.filterMode!=FilterMode.Trilinear||importer.maxTextureSize!=512)
        {
            importer.sRGBTexture=false;importer.mipmapEnabled=true;importer.filterMode=FilterMode.Trilinear;
            importer.maxTextureSize=512;importer.alphaSource=TextureImporterAlphaSource.None;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    internal void Crusher(BoxCollider box,Vector3 travel)
    {
        var t=box.transform;var scale=t.lossyScale;
        var half=Vector3.Scale(box.size,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)))*.5f;
        var s=At(0);
        new RamFace(light,t.TransformPoint(box.center),t.rotation,travel,s.cut,false).Build(half);
        new RamFace(light,t.TransformPoint(box.center),t.rotation,travel,s.distant,true).Build(half);
    }
}
