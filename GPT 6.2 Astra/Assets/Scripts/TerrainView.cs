using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    public sealed class TerrainView
    {
        public struct Tile {public Mesh Near,Far; public Vector2 Centre;public List<int> Props;}
        public readonly Tile[] Tiles;readonly BattleMap m;public readonly int Across;public readonly Mesh Overview;
        public TerrainView(BattleMap map){m=map;Across=(m.N+C.NavChunk-1)/C.NavChunk;Tiles=new Tile[Across*Across];
            for(int z=0;z<Across;z++)for(int x=0;x<Across;x++){int i=z*Across+x;
                Tiles[i]=new Tile{Near=MeshPart(x,z,1),Far=MeshPart(x,z,5),Centre=m.Center((z*C.NavChunk+C.NavChunk/2)*m.N+x*C.NavChunk+C.NavChunk/2),Props=new List<int>()};}
            for(int i=0;i<m.Props.Length;i++){int c=m.Cell(m.Props[i].P);Tiles[c/m.N/C.NavChunk*Across+c%m.N/C.NavChunk].Props.Add(i);}
            var pieces=new CombineInstance[Tiles.Length];for(int i=0;i<Tiles.Length;i++)pieces[i]=new CombineInstance{mesh=Tiles[i].Far,transform=Matrix4x4.identity};
            Overview=new Mesh{name="Map-wide relief",indexFormat=IndexFormat.UInt32};Overview.CombineMeshes(pieces,true,false);Overview.UploadMeshData(true);
        }
        Mesh MeshPart(int tx,int tz,int step){
            int sx=tx*C.NavChunk,sz=tz*C.NavChunk,nx=(Mathf.Min(C.NavChunk,m.N-sx)+step-1)/step+1,nz=(Mathf.Min(C.NavChunk,m.N-sz)+step-1)/step+1;
            var vertices=new Vector3[nx*nz];var normals=new Vector3[nx*nz];var col=new Color32[nx*nz];var uv=new Vector2[nx*nz];var tri=new int[(nx-1)*(nz-1)*6];int t=0;
            for(int z=0;z<nz;z++)for(int x=0;x<nx;x++){int xx=Mathf.Min(m.N,sx+x*step),zz=Mathf.Min(m.N,sz+z*step),v=z*nx+x;
                float h=m.Heights[zz*(m.N+1)+xx];Vector2 p=new Vector2(xx*C.NavCell,zz*C.NavCell);vertices[v]=new Vector3(p.x,Mathf.Max(0,h),p.y);uv[v]=new Vector2(h,0);
                Vector3 grad=new Vector3(m.Height(p-Vector2.right*C.NavCell)-m.Height(p+Vector2.right*C.NavCell),2*C.NavCell,m.Height(p-Vector2.up*C.NavCell)-m.Height(p+Vector2.up*C.NavCell));
                normals[v]=h<0?Vector3.up:grad.normalized;
                float noise=Mathf.PerlinNoise(xx*.047f+m.Seed*.001f,zz*.047f);
                Color shade=Color.Lerp(new Color(.32f,.43f,.34f),new Color(.62f,.65f,.42f),noise);
                shade=Color.Lerp(shade,new Color(.57f,.57f,.48f),Mathf.InverseLerp(18,45,m.SlopeAt(p)));
                if(m.Woods[m.Cell(p)]==1)shade*=.83f;col[v]=shade;
                if(x+1<nx&&z+1<nz){tri[t++]=v;tri[t++]=v+nx;tri[t++]=v+1;tri[t++]=v+1;tri[t++]=v+nx;tri[t++]=v+nx+1;}
            }
            var mesh=new Mesh{name="Relief "+tx+"-"+tz+"/"+step};mesh.vertices=vertices;mesh.normals=normals;mesh.colors32=col;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateBounds();if(step==1)mesh.UploadMeshData(true);return mesh;
        }
        public void Dispose(){Object.Destroy(Overview);foreach(var t in Tiles){Object.Destroy(t.Near);Object.Destroy(t.Far);}}
    }
}
