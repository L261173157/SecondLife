shader_type canvas_item;
render_mode unshaded;
uniform sampler2D view_color : hint_screen_texture, repeat_disable, filter_nearest;
float lightness(vec3 c) { return dot(c,vec3(.26,.61,.13)); }
void fragment() {
    // Snap the world only. Text and controls are drawn later at native resolution.
    vec2 cell = SCREEN_PIXEL_SIZE * max(1.,floor(1./SCREEN_PIXEL_SIZE.y/480.+.5));
    vec2 xy = floor(SCREEN_UV/cell);
    vec2 uv = (xy+.5)*cell;
    vec3 c = textureLod(view_color,uv,0.).rgb;
    float l = lightness(c);
    float edge = max(lightness(textureLod(view_color,uv+vec2(cell.x,0.),0.).rgb),
                     lightness(textureLod(view_color,uv+vec2(0.,cell.y),0.).rgb))-l;
    vec3 ink = vec3(.065,.077,.129);
    c = mix(c,ink,.40*smoothstep(.13,.4,edge));
    c = mix(c,vec3(.18,.27,.34),.13*(1.-l));
    float pattern = mod(xy.x+xy.y,2.)*.32+.34;
    COLOR = vec4(floor(c*31.+pattern)/31.,1.);
}
