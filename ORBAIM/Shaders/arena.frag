#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;

uniform vec3 uSurfaceColor;
uniform vec3 uGridColor;
uniform float uGridScale;
uniform vec3 uCameraPos;

out vec4 FragColor;

void main()
{
    vec2 coord = (abs(vNormal.y) > 0.5 ? vWorldPos.xz : vec2(vWorldPos.x + vWorldPos.z, vWorldPos.y)) * uGridScale;
    vec2 grid = abs(fract(coord - 0.5) - 0.5) / fwidth(coord);
    float line = min(grid.x, grid.y);
    float gridMask = 1.0 - min(line, 1.0);

    float dist = length(vWorldPos - uCameraPos);
    float fog = clamp((dist - 12.0) / 55.0, 0.0, 1.0);
    vec3 base = mix(uSurfaceColor, uGridColor, gridMask * 0.35);
    vec3 fogColor = vec3(0.031, 0.039, 0.059);
    FragColor = vec4(mix(base, fogColor, fog), 1.0);
}
