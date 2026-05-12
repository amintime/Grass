#ifndef GRASS_VERTEX_INCLUDED
#define GRASS_VERTEX_INCLUDED

#include "CubicBezier.hlsl"

struct GrassBlade {
    float3 position;
    float rotAngle;
    float hash;
    float height;
    float width;
    float tilt;
    float bend;
    float3 surfaceNorm;
    float3 color;//todo remove
    float windForce;
    float sideBend;
    float clumpColorDistanceFade;
};

StructuredBuffer<GrassBlade> _GrassBlades;
StructuredBuffer<int> Triangles;
StructuredBuffer<float3> Positions;
StructuredBuffer<float4> Colors;
StructuredBuffer<float2> Uvs;

TEXTURE2D(_GrassAlbedo);
SAMPLER(sampler_GrassAlbedo);
TEXTURE2D(_GrassGloss);
SAMPLER(sampler_GrassGloss);

CBUFFER_START(UnityPerMaterial)
    float _ClumpColorBlend;
    float _AlbedoScale;
    float _AlbedoStrength;
    float _TaperAmount;
    float _CurvedNormalAmount;
    float _p1Offset;
    float _p2Offset;
    float _WaveAmplitude;
    float _WaveSpeed;
    float _WavePower;
    float _SinOffsetRange;
    float _PushTipOscillationForward;
    float4 _TipCol;
    float _TipColLowerDist;
    float _TipColUpperDist;
    float4 _TopColor;
    float4 _BottomColor;
    float _BlendSurfaceNormalDistLower;
    float _BlendSurfaceNormalDistUpper;
    float _BottomColDistanceBrightness;
    float _WindControl;
CBUFFER_END

float3x3 AngleAxis3x3(float angle, float3 axis)
{
    float c, s;
    sincos(angle, s, c);

    float t = 1 - c;
    float x = axis.x;
    float y = axis.y;
    float z = axis.z;

    return float3x3(
        t * x * x + c, t * x * y - s * z, t * x * z + s * y,
        t * x * y + s * z, t * y * y + c, t * y * z - s * x,
        t * x * z - s * y, t * y * z + s * x, t * z * z + c
        );
}

float3 GetP0()
{
    return float3(0,0,0);
}

float3 GetP3(float height, float tilt)
{
    float p3y = tilt * height;
    float p3x = sqrt(height * height - p3y * p3y);
    return float3(-p3x, p3y, 0);
}

void GetP1P2(float3 p0, float3 p3, float hash, float bend, float windForce, out float3 p1, out float3 p2)
{
    p1 = lerp(p0, p3, 0.33);
    p2 = lerp(p0, p3, 0.66);

    float3 bladeDir = normalize(p3 - p0);
    float3 bezCtrlOffsetDir = normalize(cross(bladeDir, float3(0,0,1)));

    p1 += bezCtrlOffsetDir * bend * _p1Offset;
    p2 += bezCtrlOffsetDir * bend * _p2Offset;

    _WaveAmplitude = lerp(0, _WaveAmplitude, _WindControl);
    _WaveSpeed = lerp(0, _WaveSpeed, _WindControl);

    float mult = 1 - bend;

    float p2WindEffect = pow(0.66, _WavePower) * (_WaveAmplitude / 100) * sin((_Time.y + hash * 2 * PI) * _WaveSpeed + 0.66 * 2 * PI * _SinOffsetRange) * windForce;
    float p3WindEffect = pow(1.0, _WavePower) * (_WaveAmplitude / 100) * sin((_Time.y + hash * 2 * PI) * _WaveSpeed + 1.0 * 2 * PI * _SinOffsetRange) * windForce;

    p3WindEffect = (p3WindEffect) - _PushTipOscillationForward * mult * (pow(1.0, _WavePower) * _WaveAmplitude / 100) / 2;

    p2 += bezCtrlOffsetDir * p2WindEffect;
    p3 += bezCtrlOffsetDir * p3WindEffect;
}

void VertexGrass(int vertexID, int instanceID, out float t, out float3 position, out float3 originalNorm, out float3 curvedNorm, out float3 surfaceNorm, out float2 vertexUV)
{
    int positionIndex = Triangles[vertexID];
    float4 vertColor = Colors[positionIndex];
    float2 uv = Uvs[positionIndex];

    GrassBlade blade = _GrassBlades[instanceID];
    float height = blade.height;
    float tilt = blade.tilt;
    float hash = blade.hash;
    float bend = blade.bend;
    float windForce = blade.windForce;

    float3 p0 = GetP0();

    float3 p3 = GetP3(height, tilt);

    float3 p1 = float3(0,0,0);
    float3 p2 = float3(0,0,0);
    GetP1P2(p0, p3, hash, bend, windForce, p1, p2);

    t = vertColor.r;
    float side = vertColor.g * 2 - 1;

    float3 centerPos = CubicBezier(p0, p1, p2, p3, t);

    float3 tangent = normalize(CubicBezierTangent(p0, p1, p2, p3, t));
    originalNorm = normalize(cross(tangent, float3(0,0,1)));

    curvedNorm = originalNorm;
    curvedNorm.z += side * pow(_CurvedNormalAmount, 1);
    curvedNorm = normalize(curvedNorm);

    float width = (blade.width) * (1 - _TaperAmount * t);
    position = centerPos + float3(0, 0, side * width);

    float angle = blade.rotAngle;
    float sideBend = blade.sideBend;

    float3x3 rotMat = AngleAxis3x3(-angle, float3(0,1,0));
    float3x3 sideRot = AngleAxis3x3(sideBend, normalize(tangent));

    position = position - centerPos;

    originalNorm = mul(sideRot, originalNorm);
    curvedNorm = mul(sideRot, curvedNorm);
    position = mul(sideRot, position);

    position = position + centerPos;

    originalNorm = mul(rotMat, originalNorm);
    curvedNorm = mul(rotMat, curvedNorm);
    position = mul(rotMat, position);

    position += blade.position;
    surfaceNorm = blade.surfaceNorm;
    vertexUV = uv;
}

void VertexGrassDepth(int vertexID, int instanceID, out float3 position)
{
    int positionIndex = Triangles[vertexID];
    float4 vertColor = Colors[positionIndex];
    float2 uv = Uvs[positionIndex];

    GrassBlade blade = _GrassBlades[instanceID];
    float height = blade.height;
    float tilt = blade.tilt;
    float hash = blade.hash;
    float bend = blade.bend;
    float windForce = blade.windForce;

    float3 p0 = GetP0();

    float3 p3 = GetP3(height, tilt);

    float3 p1 = float3(0,0,0);
    float3 p2 = float3(0,0,0);
    GetP1P2(p0, p3, hash, bend, windForce, p1, p2);

    float t = vertColor.r;
    float side = vertColor.g * 2 - 1;

    float3 centerPos = CubicBezier(p0, p1, p2, p3, t);

    float3 tangent = normalize(CubicBezierTangent(p0, p1, p2, p3, t));

    float width = (blade.width) * (1 - _TaperAmount * t);
    position = centerPos + float3(0, 0, side * width);

    float angle = blade.rotAngle;
    float sideBend = blade.sideBend;

    float3x3 rotMat = AngleAxis3x3(-angle, float3(0,1,0));
    float3x3 sideRot = AngleAxis3x3(sideBend, normalize(tangent));

    position = position - centerPos;
    position = mul(sideRot, position);
    position = position + centerPos;
    position = mul(rotMat, position);

    position += blade.position;
}
#endif // GRASS_VERTEX_INCLUDED