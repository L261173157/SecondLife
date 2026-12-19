shader_type spatial;
render_mode unshaded, cull_disabled;
uniform float phase;
uniform float daylight=1.;
varying vec3 world;
void vertex(){
    world=(MODEL_MATRIX * vec4(VERTEX,1.)).xyz;
    VERTEX.y+=0.012*sin(world.x*3.+phase+world.z*3.);
}
float hash(vec2 p){
    return fract(sin(dot(p,vec2(41.27,65.13)))*13485.141);
}
void fragment(){
    vec2 p=world.xz;
    float d=clamp((p.y-3.5)/2.6,0.,1.);
    float wave=sin(p.x*2.5+p.y*8.+phase)*.09+sin(p.x*4.1-p.y*17.-phase*.68)*.03;
    vec3 jade=mix(vec3(.12,.28,.29),vec3(.13,.47,.46),d+wave);
    vec2 grid=vec2(p.x*1.2-phase*.41,p.y*10.+wave);
    float noise=hash(floor(grid));
    float lip=step(.82,noise)*step(.85,fract(grid.y))*smoothstep(.1,.32,fract(grid.x))*(1.-smoothstep(.52,.9,fract(grid.x)));
    float shadow=1.-smoothstep(.05,.53,d+wave);
    ALBEDO=(jade+vec3(.015,.025,.023)*noise+vec3(.46,.5,.44)*lip)*(1.-shadow*.42)*daylight;
}
