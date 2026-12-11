// Transcripcion literal de "Sprites/Color" (shader propio del bundle android_game_s28_effect_lv0_1021; material "corrupt" de victim_bf; GLES3 hw_tier00 extraido con UnityPy: m_SubProgramBlob lz4 + m_ParsedForm.m_State).
// Ambos passes: Blend One OneMinusSrcAlpha, ZTest LEqual, ZWrite Off, Cull Off; vertice: xy*_Flip.xy -> ObjectToWorld -> VP.
// Pass 0 (sprite): color = in_COLOR*_Color*_RendererColor; frag: c = tex*color; rgb = c.rgb*c.a (premultiplicado).
// Pass 1 (overlay): vertice: color*_RendererColor (sin uso en el fragmento); frag: a = tex.a*_OverlayColor.a; rgb = _OverlayColor.rgb*a.
// _CostumeColor esta declarada en Properties pero no la usa ningun pass (verificado en los 12 subprogramas GLES3). Las variantes PIXELSNAP_ON/ETC1_EXTERNAL_ALPHA no se usan (PixelSnap=0, _EnableExternalAlpha=0).
Shader "BBPC/SpritesColor" {
Properties {
 [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" { }
 _Color ("Tint", Color) = (1,1,1,1)
 _CostumeColor ("CostumeColor", Color) = (1,1,1,1)
 _OverlayColor ("OverlayColor", Color) = (1,1,1,1)
 [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
 [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
 [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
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
  v2f vert(appdata v)
  {
   v2f o; float4 p = float4(v.pos.xy * _Flip.xy, v.pos.z, 1.0);
   o.clip = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, p));
   o.col = v.col * _Color * _RendererColor; o.uv = v.uv; return o;
  }
  fixed4 frag(v2f i) : SV_Target { fixed4 c = tex2D(_MainTex, i.uv) * i.col; c.rgb *= c.a; return c; }
  ENDCG
 }
 Pass {
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex;
  float4 _OverlayColor;
  CBUFFER_START(UnityPerDrawSprite) fixed4 _RendererColor; fixed2 _Flip; float _EnableExternalAlpha; CBUFFER_END
  struct appdata { float4 pos : POSITION; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
  v2f vert(appdata v)
  {
   v2f o; float4 p = float4(v.pos.xy * _Flip.xy, v.pos.z, 1.0);
   o.clip = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, p)); o.uv = v.uv; return o;
  }
  float4 frag(v2f i) : SV_Target { float4 r; r.w = tex2D(_MainTex, i.uv).w * _OverlayColor.w; r.xyz = r.www * _OverlayColor.xyz; return r; }
  ENDCG
 }
}
}
