#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;

uniform vec3 uBaseColor;
uniform vec3 uEmissiveColor;
uniform float uHitFlash;
uniform vec3 uCameraPos;
uniform vec3 uLightDir;

out vec4 FragColor;

void main()
{
    vec3 N = normalize(vNormal);
    vec3 L = normalize(-uLightDir);
    vec3 V = normalize(uCameraPos - vWorldPos);
    vec3 H = normalize(L + V);

    float diff = max(dot(N, L), 0.0);
    float spec = pow(max(dot(N, H), 0.0), 48.0);
    float fresnel = pow(1.0 - max(dot(N, V), 0.0), 3.0);

    vec3 ambient = uBaseColor * 0.25;
    vec3 diffuse = uBaseColor * diff * 0.75;
    vec3 specular = vec3(1.0) * spec * 0.45;
    vec3 rim = uEmissiveColor * fresnel * 0.65;

    vec3 color = ambient + diffuse + specular + rim;
    color = mix(color, vec3(1.0), clamp(uHitFlash, 0.0, 1.0));
    FragColor = vec4(color, 1.0);
}
