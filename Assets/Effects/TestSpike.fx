sampler uImage0 : register(s0);
float globalTime;
float4 uColor = float4(1.0, 0.55, 0.2, 1.0);

// P0b spike shader. Sprite contract: s0 = sprite texture, COLOR0 + TEXCOORD0 in, premultiplied alpha out.
float4 PixelShaderFunction(float4 baseColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float4 tex = tex2D(uImage0, coords);
    float pulse = 0.5 + 0.5 * sin(globalTime * 3.0 + coords.x * 6.2831);
    float3 rgb = lerp(uColor.rgb, float3(coords.x, coords.y, 1.0 - coords.x), pulse) * tex.rgb;
    float a = tex.a * baseColor.a * uColor.a;
    return float4(rgb * a, a);
}

technique Technique1
{
    pass AutoloadPass
    {
        PixelShader = compile ps_3_0 PixelShaderFunction();
    }
}