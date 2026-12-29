// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2016 Gavin Clayton
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Web Site:        http://www.dfworkshop.net
// Contact:         Gavin Clayton (interkarma@dfworkshop.net)
// Project Page:    https://github.com/Interkarma/daggerfall-unity

Shader "Daggerfall/Tilemap" {
	Properties {
		// These params are required to stop terrain system throwing errors
		// However we won't be using them as Unity likes to init these textures
		// and will overwrite any assignments we already made
		// TODO: Combine splat painting with tilemapping
		[HideInInspector] _MainTex("BaseMap (RGB)", 2D) = "white" {}
		[HideInInspector] _Control ("Control (RGBA)", 2D) = "red" {}
		[HideInInspector] _SplatTex3("Layer 3 (A)", 2D) = "white" {}
		[HideInInspector] _SplatTex2("Layer 2 (B)", 2D) = "white" {}
		[HideInInspector] _SplatTex1("Layer 1 (G)", 2D) = "white" {}
		[HideInInspector] _SplatTex0("Layer 0 (R)", 2D) = "white" {}

		// These params are used for our shader
		_TileAtlasTex ("Tileset Atlas (RGB)", 2D) = "white" {}
		_TilemapTex("Tilemap (R)", 2D) = "red" {}
		_BumpMap("Normal Map", 2D) = "bump" {}
		_TilesetDim("Tileset Dimension (in tiles)", Int) = 16
		_TilemapDim("Tilemap Dimension (in tiles)", Int) = 128
		_MaxIndex("Max Tileset Index", Int) = 255
		_AtlasSize("Atlas Size (in pixels)", Float) = 2048.0
		_GutterSize("Gutter Size (in pixels)", Float) = 32.0
		_ProjectNSeaSandColor("ProjectN shallow seabed", Color) = (0.52, 0.48, 0.35, 1)
		_ProjectNSeaDeepColor("ProjectN deep seabed", Color) = (0.08, 0.13, 0.16, 1)
		_ProjectNSeaBlendDepth("ProjectN seabed depth blend", Float) = 55
	}
	SubShader {
		Tags { "RenderType"="Opaque" }
		LOD 200
		
		CGPROGRAM
		#pragma target 3.0
		#pragma surface surf Lambert
		#pragma glsl

		sampler2D _TileAtlasTex;
		sampler2D _TilemapTex;
		sampler2D _BumpMap;
		uint _TilesetDim;
		uint _TilemapDim;
		uint _MaxIndex;
		float _AtlasSize;
		float _GutterSize;
		float _ProjectNOceanY;
		fixed4 _ProjectNSeaSandColor;
		fixed4 _ProjectNSeaDeepColor;
		float _ProjectNSeaBlendDepth;

		struct Input
		{
			float2 uv_MainTex;
			float2 uv_BumpMap;
			float3 worldPos;
		};

		void surf (Input IN, inout SurfaceOutput o)
		{
			float2 unwrappedUV = IN.uv_MainTex * _TilemapDim;

			// Tilemap stores record in R and orientation in G. The atlas has four
			// variants per record laid out sequentially in record * 4 + orientation order.
			fixed4 tileSample = tex2D(_TilemapTex, floor(unwrappedUV) / _TilemapDim);
			uint record = tileSample.r * _MaxIndex + 0.5;
			uint orientation = tileSample.g * _MaxIndex + 0.5;
			uint index = record * 4 + orientation;
			uint xpos = index % _TilesetDim;
			uint ypos = index / _TilesetDim;
			float2 uv = float2(xpos, ypos) / _TilesetDim;

			// Offset to fragment position inside tile
			float slotUV = 1.0 / _TilesetDim;
			float gutterUV = _GutterSize / _AtlasSize;
			float contentUV = max(0.0001, slotUV - 2.0 * gutterUV);
			float2 uvr = unwrappedUV * contentUV;
			uv += gutterUV + frac(unwrappedUV) * contentUV;
			half4 c = tex2Dgrad(_TileAtlasTex, uv, ddx(uvr), ddy(uvr));
			o.Albedo = c.rgb;
			o.Alpha = c.a;
			o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_BumpMap));

			// ProjectN: replace the vanilla seabed look below the ocean line
			// with a depth-graded sand/silt palette while retaining local grain.
			float seaDepth = saturate((_ProjectNOceanY - IN.worldPos.y) / max(1.0, _ProjectNSeaBlendDepth));
			if (seaDepth > 0.001)
			{
				fixed3 seaColor = lerp(_ProjectNSeaSandColor.rgb, _ProjectNSeaDeepColor.rgb, pow(seaDepth, 0.65));
				float grain = dot(c.rgb, fixed3(0.299, 0.587, 0.114));
				seaColor *= lerp(0.70, 1.22, grain);
				float replace = saturate((_ProjectNOceanY - IN.worldPos.y) / 0.30);
				o.Albedo = lerp(o.Albedo, seaColor, replace);
			}
		}
		ENDCG
	} 
	FallBack "Mobile/VertexLit"
}
