// Transcripcion del GLSL GLES3 de "Sprites/Overlay", shader propio del bundle win_animation "corrosion" de S29 (UnityPy: compressedBlob lz4 + m_ParsedForm.m_State).
// Estado original: Blend One OneMinusSrcAlpha en los dos passes, ZTest LEqual, ZWrite Off, Cull Off.
// Pass 0: sprite normal (color premultiplicado). Pass 1: _OverlayTex sobre toda la malla del sprite; la UV se normaliza con _UVRect (min.xy,max.zw = GetOuterUV del sprite, RoleEntryAnim.WriteUVRectToShader)
// y _RowCount/_OverlayID eligen la columna. No muestrea _MainTex: el recorte es el de la malla. Las variantes PIXELSNAP_ON / ETC1_EXTERNAL_ALPHA no se usan (PixelSnap=0, _EnableExternalAlpha=0).
Shader "BBPC/SpritesOverlay" {
Properties {
 [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" { }
 _Color ("Tint", Color) = (1,1,1,1)
 [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
 [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
 _OverlayTex ("OverlayTex", 2D) = "white" { }
 _OverlayColor ("OverlayColor", Color) = (1,1,1,1)
 _RowCount ("RowCount", Int) = 1
 _OverlayID ("OverlayID", Float) = 0
 _UVRect ("UVRect", Vector) = (0,0,1,1)
}
SubShader {
 Tags { "CanUseSpriteAtlas" = "true" "IGNOREPROJECTOR" = "true" "PreviewType" = "Plane" "QUEUE" = "Transparent" "RenderType" = "Transparent" }
 Blend One OneMinusSrcAlpha
 ZWrite Off
 Cull Off
 Pass {
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex;
  fixed4 _Color;
  CBUFFER_START(UnityPerDrawSprite) fixed4 _RendererColor; fixed2 _Flip; float _EnableExternalAlpha; CBUFFER_END // como UnitySprites.cginc: lo rellena el SpriteRenderer en cada draw
  struct appdata { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; fixed4 col : COLOR0; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.clip = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, float4(v.pos.xy * _Flip.xy, v.pos.z, 1.0))); o.col = v.col * _Color * _RendererColor; o.uv = v.uv; return o; }
  fixed4 frag(v2f i) : SV_Target { fixed4 c = tex2D(_MainTex, i.uv) * i.col; c.rgb *= c.a; return c; }
  ENDCG
 }
 Pass {
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _OverlayTex; float4 _MainTex_ST, _OverlayColor, _UVRect; float _OverlayID; int _RowCount;
  struct appdata { float4 pos : POSITION; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.clip = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, float4(v.pos.xyz, 1.0))); o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw; return o; } // este pass no aplica _Flip
  float4 frag(v2f i) : SV_Target
  {
   float s = _OverlayID >= -_OverlayID ? 1.0 : -1.0, rows = (float)_RowCount, col = floor(rows * (frac(s * _OverlayID) * s));
   float2 q = (i.uv - _UVRect.xy) / (_UVRect.zw - _UVRect.xy);
   float4 c = tex2D(_OverlayTex, float2((col + q.x) / rows, q.y)) * _OverlayColor; return c.wwww * c;
  }
  ENDCG
 }
}
}
