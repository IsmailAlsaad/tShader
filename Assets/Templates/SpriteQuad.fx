// tShader sprite template v1 (docs/SHADER_CONTRACT.md). Marker lines (// @@NAME@@) are replaced by the code generator.
// This file compiles as-is: with no graph it draws the sprite times the vertex color.
#define PS_PROFILE ps_3_0

sampler uImage0 : register(s0);
// @@SAMPLERS@@
float globalTime;
float2 textureSize0;
// @@PROPERTIES@@

float4 PixelShaderFunction(float4 baseColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    // @@BODY_BEGIN@@
    float4 tex = tex2D(uImage0, coords);
    float3 outColor = tex.rgb * baseColor.rgb;
    float outAlpha = tex.a * baseColor.a;
    // @@BODY_END@@
    return float4(outColor * outAlpha, outAlpha);
}

technique Technique1
{
    pass AutoloadPass
    {
        PixelShader = compile PS_PROFILE PixelShaderFunction();
    }
}