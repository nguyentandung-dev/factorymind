import * as THREE from 'three'

export function mountPress(canvas: HTMLCanvasElement, lost: () => void) {
    const context = canvas.getContext('webgl2', { antialias: true, alpha: true, powerPreference: 'low-power' })
    if (!context) throw Error('WebGL unavailable')
    const renderer = new THREE.WebGLRenderer({ canvas, context, alpha: true })
    renderer.setPixelRatio(Math.min(devicePixelRatio, 1.5))
    const scene = new THREE.Scene()
    const camera = new THREE.OrthographicCamera(-4, 4, 4, -4, .1, 60)
    const light = new THREE.DirectionalLight(0xfff5df, 2.5)
    light.position.set(-4, 9, 6)
    scene.add(light, new THREE.HemisphereLight(0xffffff, 0x99887a, 1.8))
    const steel = new THREE.MeshStandardMaterial({ color: 0x97a2a6, metalness: .34, roughness: .46 })
    const iron = new THREE.MeshStandardMaterial({ color: 0x373c40, metalness: .25 })
    const red = new THREE.MeshStandardMaterial({ color: 0xbc3226, metalness: .18 })
    const silver = new THREE.MeshStandardMaterial({ color: 0xe0e3de, metalness: .39 })
    const outline = new THREE.LineBasicMaterial({ color: 0x242726, transparent: true, opacity: .72 })
    const ram = new THREE.Group(), wheel = new THREE.Group()
    scene.add(ram, wheel)
    function part(geometry: THREE.BufferGeometry, material: THREE.Material, x: number, y: number, z: number,
        parent: THREE.Object3D = scene, edges = true) {
        const mesh = new THREE.Mesh(geometry, material)
        mesh.position.set(x, y, z)
        if (edges) mesh.add(new THREE.LineSegments(new THREE.EdgesGeometry(geometry, 28), outline))
        parent.add(mesh)
        return mesh
    }
    const box = (x: number,y: number,z: number,w: number,h: number,d: number,m: THREE.Material,group?: THREE.Group) =>
        part(new THREE.BoxGeometry(w,h,d),m,x,y,z,group)
    const cylinder = (x: number,y: number,z: number,r: number,h: number,m: THREE.Material,group?: THREE.Group) =>
        part(new THREE.CylinderGeometry(r,r,h,36),m,x,y,z,group)
    function disc(x:number,y:number,z:number,r:number,d:number,m:THREE.Material,group?:THREE.Group) {
        const mesh = cylinder(x,y,z,r,d,m,group)
        mesh.rotation.x = Math.PI/2
        return mesh
    }

    // Soft contact shadow, baked once without a shadow-map pass.
    const pixels = new Uint8Array(128*128*4)
    for (let i=0;i<128*128;i++) {
        const radius = ((i%128-64)/64)**4 + ((Math.floor(i/128)-64)/64)**4
        pixels[4*i+1] = 94*Math.exp(-5*radius)
    }
    const texture = new THREE.DataTexture(pixels,128,128,THREE.RGBAFormat)
    texture.magFilter = THREE.LinearFilter
    texture.needsUpdate = true
    const shade = new THREE.MeshBasicMaterial({ color: 0x181714, transparent:true, alphaMap:texture })
    part(new THREE.PlaneGeometry(8,5),shade,.18,-.01,-.1,scene,false).rotation.x=-Math.PI/2
    box(0,.16,0,4.6,.32,2.65,iron)
    box(0,.65,0,4.22,.72,2.28,steel)
    box(0,1.1,0,4.45,.2,2.5,iron)
    box(0,1.26,0,2.48,.14,1.56,silver)
    for (let i=-4;i<=4;i++) box(i*.17,.63,1.145,.08,.31,.03,iron)
    for (const side of [-1,1]) {
        const x = side*1.84
        box(x,2.73,0,.49,3.1,1.8,steel)
        box(x,2.7,.92,.23,2.7,.08,iron)
        cylinder(side*1.39,2.66,.08,.105,2.93,silver)
        cylinder(side*1.39,0,.08,.18,.49,iron,ram)
        for (const y of [.5,.85,4.38,4.87]) disc(x,y,1.17,.075,.09,iron)
    }
    box(0,4.59,0,4.44,.91,2.28,steel)
    box(0,4.21,0,4.5,.19,2.34,red)
    box(0,5.23,-.25,2.12,.4,1.36,iron)
    for (let i=-3;i<=3;i++) box(2.23,4.65,i*.19,.04,.43,.08,iron)
    box(2.33,3,.72,.74,1.13,.64,steel)
    box(2.33,3.2,1.06,.58,.41,.06,iron)
    disc(2.18,2.69,1.09,.075,.08,iron)
    disc(2.48,2.69,1.09,.116,.12,red)
    box(0,0,0,3.08,.38,1.85,red,ram)
    box(0,-.27,0,1.94,.16,1.24,iron,ram)
    cylinder(0,.94,0,.38,1.55,silver,ram)
    box(0,.15,1.05,.39,.32,.76,iron,ram)
    disc(0,.16,1.56,.15,.26,silver,ram)
    wheel.position.set(0,4.8,1.27)
    disc(0,0,0,.89,.21,iron,wheel)
    disc(0,0,.13,.77,.1,red,wheel)
    disc(0,0,.21,.23,.13,steel,wheel)
    for(let i=0;i<6;i++) {
        const a=i*Math.PI/3
        disc(.57*Math.cos(a),.57*Math.sin(a),.19,.105,.06,iron,wheel)
    }
    const radius=.47, length=2.04
    disc(0,radius,.32,.145,.27,silver,wheel)
    const rod=box(0,0,1.57,.17,length,.13,steel)
    let angle=1, yaw=.57, pitch=.35, zoom=1, frame=0, last=0, playing=false, dirty=true
    function draw() {
        // The rod length stays fixed while the crosshead travels along the vertical guides.
        const x=-radius*Math.sin(angle), y=4.8+radius*Math.cos(angle)
        const joint=y-Math.sqrt(length*length-x*x)
        ram.position.y=joint-.16
        rod.position.set(x/2,(joint+y)/2,1.57)
        rod.rotation.z=-Math.asin(x/length)
        wheel.rotation.z=angle
        const ratio=canvas.clientWidth/Math.max(1,canvas.clientHeight)
        camera.top=Math.max(3.55,3.7/Math.max(.1,ratio))/zoom
        camera.bottom=-camera.top
        camera.right=camera.top*ratio
        camera.left=-camera.right
        camera.position.set(15*Math.sin(yaw)*Math.cos(pitch),2.68+15*Math.sin(pitch),15*Math.cos(yaw)*Math.cos(pitch))
        camera.lookAt(0,2.68,0)
        camera.updateProjectionMatrix()
        renderer.render(scene,camera)
    }
    function tick(now:number) {
        frame=0
        if (document.hidden || !canvas.clientWidth) return
        if (dirty || now-last>=1000/30) {
            if (playing && last) angle+=Math.min(80,now-last)*Math.PI/3400
            last=now
            dirty=false
            draw()
        }
        if (playing) frame=requestAnimationFrame(tick)
    }
    function refresh() {
        dirty=true
        if (!frame && !document.hidden) frame=requestAnimationFrame(tick)
    }
    function resize() {
        if (canvas.clientWidth) renderer.setSize(canvas.clientWidth,canvas.clientHeight,false)
        last=0
        refresh()
    }
    const observer=new ResizeObserver(resize)
    observer.observe(canvas)
    document.addEventListener('visibilitychange',resize)
    canvas.addEventListener('webglcontextlost',lost)
    return {
        play(value:boolean) { playing=value; last=0; refresh() },
        move(dx=0,dy=0,dz=0) {
            yaw+=dx
            pitch=THREE.MathUtils.clamp(pitch+dy,.04,1.25)
            zoom=THREE.MathUtils.clamp(zoom+dz,.68,1.65)
            refresh()
        },
        reset() { yaw=.57; pitch=.35; zoom=1; refresh() },
        dispose() {
            cancelAnimationFrame(frame)
            observer.disconnect()
            document.removeEventListener('visibilitychange',resize)
            canvas.removeEventListener('webglcontextlost',lost)
            scene.traverse(obj=>{
                if (obj instanceof THREE.Mesh || obj instanceof THREE.LineSegments) obj.geometry.dispose()
            })
            for(const material of [steel,iron,red,silver,outline,shade,texture]) material.dispose()
            renderer.dispose()
            renderer.forceContextLoss()
        },
    }
}
