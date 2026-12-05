#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;

uniform vec3 uSurfaceColor;
uniform vec3 uGridColor;
uniform float uGridScale;
uniform vec3 uCameraPos;
uniform vec3 uFogColor;
uniform vec3 uAmbientColor;
uniform vec3 uLightDir;
uniform vec3 uLightColor;
uniform float uAmbientStrength;

out vec4 FragColor;

void main()
{
    vec2 coord = (abs(vNormal.y) > 0.5 ? vWorldPos.xz : vec2(vWorldPos.x + vWorldPos.z, vWorldPos.y)) * uGridScale;
    vec2 grid = abs(fract(coord - 0.5) - 0.5) / max(fwidth(coord), vec2(0.0005));
    float line = min(grid.x, grid.y);
    float gridMask = 1.0 - min(line, 1.0);

    vec2 majorCoord = coord * 0.25;
    vec2 majorGrid = abs(fract(majorCoord - 0.5) - 0.5) / max(fwidth(majorCoord), vec2(0.0005));
    float majorLine = min(majorGrid.x, majorGrid.y);
    float majorMask = 1.0 - min(majorLine, 1.0);

    vec3 N = normalize(vNormal);
    vec3 L = normalize(-uLightDir);
    vec3 V = normalize(uCameraPos - vWorldPos);
    vec3 H = normalize(L + V);

    float diff = max(dot(N, L), 0.0);
    float sheen = pow(max(dot(N, H), 0.0), 28.0) * 0.14;

    vec3 litSurface = uSurfaceColor * (uAmbientColor * uAmbientStrength + uLightColor * diff * 0.72) + uLightColor * sheen;
    vec3 base = mix(litSurface, uGridColor * 1.15, gridMask * 0.30 + majorMask * 0.28);

    float dist = length(vWorldPos - uCameraPos);
    float fog = clamp((dist - 10.0) / 48.0, 0.0, 0.94);
    FragColor = vec4(mix(base, uFogColor, fog), 1.0);
}

