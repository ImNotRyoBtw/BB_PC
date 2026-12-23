// PostEffect/BlackWhite (recurso "BW" del APK; GLES3 leido del blob compilado): gris 0.2125/0.7154/0.0721 dentro de Gray y copia sin tocar dentro de Ignore.
// El original lo aplica con BlackAndWhite.OnRenderImage en la camara del dialogo; aqui es un rectangulo a pantalla completa del Canvas (uv del Image = uv del Canvas) sobre la imagen ya dibujada.
Shader "BBPC/BlackWhiteRect" {
Properties {
 [PerRendererData] _MainTex ("Texture", 2D) = "white" { }
}
SubShader {
 Tags { "Queue" = "Transparent" "IgnoreProjector" = "true" "RenderType" = "Transparent" }
 GrabPass { }
 Pass {
  Blend Off
  ZWrite Off
  Cull Off
  Lighting Off
  ZTest Always
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _GrabTexture;
  float _GrayFactor, _GrayXMin, _GrayXMax, _GrayYMin, _GrayYMax, _IgnoreXMin, _IgnoreXMax, _IgnoreYMin, _IgnoreYMax;
  struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
  struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 grab : TEXCOORD1; };
  v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.grab = ComputeGrabScreenPos(o.pos); return o; }
  fixed4 frag(v2f i) : SV_Target
  {
   if (i.uv.x >= _IgnoreXMin && i.uv.x <= _IgnoreXMax && i.uv.y >= _IgnoreYMin && i.uv.y <= _IgnoreYMax) discard;
   if (i.uv.x < _GrayXMin || i.uv.x > _GrayXMax || i.uv.y < _GrayYMin || i.uv.y > _GrayYMax) discard;
   fixed3 c = tex2Dproj(_GrabTexture, UNITY_PROJ_COORD(i.grab)).rgb;
   fixed g = dot(c, fixed3(0.2125, 0.7154, 0.0721));
   return fixed4(lerp(c, g.xxx, _GrayFactor), 1);
  }
  ENDCG
 }
}
}
