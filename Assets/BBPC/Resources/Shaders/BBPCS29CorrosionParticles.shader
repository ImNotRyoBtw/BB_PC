// Transcripcion del GLSL GLES3 de "TapMusic/S29/Corrosion Particles", shader propio del bundle win_animation "corrosion" de S29 (UnityPy: compressedBlob lz4 + m_ParsedForm.m_State).
// Estado original: Blend SrcAlpha [_DstBlend] (tambien en alfa), ZTest LEqual, ZWrite Off, Cull Off.
Shader "BBPC/S29CorrosionParticles" {
Properties {
 _MainTex ("Main", 2D) = "white" { }
 _TintColor ("Tint", Color) = (1,1,1,1)
 _Fade ("Fade", Range(0,1)) = 0
 _DstBlend ("DstBlend", Float) = 10
}
SubShader {
 Tags { "IGNOREPROJECTOR" = "true" "QUEUE" = "Transparent" "RenderType" = "Transparent" }
 Blend SrcAlpha [_DstBlend]
 ZWrite Off
 Cull Off
 Pass {
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex; fixed4 _TintColor; float _Fade;
  struct appdata { float4 pos : POSITION; fixed4 col : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; fixed4 col : COLOR0; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.clip = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, float4(v.pos.xyz, 1.0))); o.col = v.col * _TintColor; o.uv = v.uv; return o; }
  float4 frag(v2f i) : SV_Target { float4 c = tex2D(_MainTex, i.uv) * i.col; c.a *= saturate(_Fade); return c; }
  ENDCG
 }
}
}
