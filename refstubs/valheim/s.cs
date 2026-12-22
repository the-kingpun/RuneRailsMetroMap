using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.UI;
public class Game : MonoBehaviour { }
public class Minimap : MonoBehaviour { public RawImage m_mapImageLarge, m_mapImageSmall; public float m_pixelSize; public int m_textureSize; }
public class MessageHud : MonoBehaviour { public enum MessageType { TopLeft=1, Center=2 } }
public class Character : MonoBehaviour { public virtual void Message(MessageHud.MessageType t,string s,int a=0,Sprite i=null,bool b=false)=>throw null; }
public class Humanoid : Character { }
public class Player : Humanoid { public static Player m_localPlayer; }
public struct ZDOID { }
public class ZDO { public ZDOID m_uid; public bool IsValid()=>throw null; public int GetPrefab()=>throw null; public Vector3 GetPosition()=>throw null; public Quaternion GetRotation()=>throw null; public string GetString(int h,string d="")=>throw null; public string GetString(string h,string d="")=>throw null; public bool GetBool(int h,bool d=false)=>throw null; public float GetFloat(int h,float d=0f)=>throw null; public void Set(int h,string v)=>throw null; public void Set(int h,bool v)=>throw null; public void Set(int h,float v)=>throw null; }
public class ZDOMan { public static ZDOMan instance=>throw null; public Dictionary<ZDOID,ZDO> m_objectsByID; }
public class ZNetView : MonoBehaviour { public ZDO GetZDO()=>throw null; public bool IsValid()=>throw null; public bool IsOwner()=>throw null; public void ClaimOwnership()=>throw null; }
public class ZNet : MonoBehaviour { public static ZNet instance=>throw null; public bool IsServer()=>throw null; public long GetWorldUID()=>throw null; }
public class ZNetScene : MonoBehaviour { public static ZNetScene instance=>throw null; public GameObject GetPrefab(int h)=>throw null; public GameObject GetPrefab(string h)=>throw null; }
public class ZPackage { public ZPackage()=>throw null; public void Write(byte[] b)=>throw null; public void Write(int b)=>throw null; public void Write(ZDOID b)=>throw null; public void Write(Vector3 b)=>throw null; public byte[] ReadByteArray()=>throw null; public int ReadInt()=>throw null; public ZDOID ReadZDOID()=>throw null; public Vector3 ReadVector3()=>throw null; }
public class ZRoutedRpc { public const long Everybody=0; public static ZRoutedRpc instance=>throw null; public long GetServerPeerID()=>throw null; public void InvokeRoutedRPC(long t,string m,params object[] p)=>throw null; public void InvokeRoutedRPC(string m,params object[] p)=>throw null; public void Register(string n,Action<long> f)=>throw null; public void Register<T>(string n,Action<long,T> f)=>throw null; }
public class PieceTable : MonoBehaviour { public List<GameObject> m_pieces; }
public class ItemDrop : MonoBehaviour { public ItemData m_itemData; public class ItemData { public SharedData m_shared; public class SharedData { public PieceTable m_buildPieces; } } }
public class Piece : MonoBehaviour { public bool m_clipEverything,m_groundPiece,m_groundOnly; public static void GetAllPiecesInRadius(Vector3 p,float r,List<Piece> l)=>throw null; public class Requirement{} public enum PieceCategory{Misc} }
public class WearNTear : MonoBehaviour { public GameObject m_new,m_worn,m_broken; public bool m_noRoofWear,m_noSupportWear; }
public class PrivateArea : MonoBehaviour { public static bool CheckAccess(Vector3 p,float r=0f,bool f=true,bool w=false)=>throw null; }
public interface Hoverable { string GetHoverText(); string GetHoverName(); float GetHoverOffset(); }
public interface Interactable { bool Interact(Humanoid u,bool hold,bool alt); bool UseItem(Humanoid u,ItemDrop.ItemData i); }
public interface TextReceiver { string GetText(); void SetText(string t); }
public class TextInput : MonoBehaviour { public static TextInput instance=>throw null; public void RequestText(TextReceiver r,string t,int n)=>throw null; }
