import { useEffect, useRef, useState } from 'react'
import { Minus, Pause, Play, Plus, RotateCcw } from 'lucide-react'
import { Press } from './machine'
import { t } from './locale'

type Scene = ReturnType<typeof import('./press').mountPress>

export function Simulation() {
    const canvas = useRef<HTMLCanvasElement>(null)
    const scene = useRef<Scene | null>(null)
    const [ready, setReady] = useState(false)
    const [failed, fail] = useState(false)
    const [playing, play] = useState(() => !matchMedia('(prefers-reduced-motion: reduce)').matches)
    useEffect(() => {
        const motion = matchMedia('(prefers-reduced-motion: reduce)')
        const desktop = matchMedia('(min-width: 881px)')
        let disposed = false
        function stop() {
            scene.current?.dispose()
            scene.current = null
            setReady(false)
        }
        function fallback() { stop(); fail(true) }
        async function setup() {
            if (!desktop.matches) return stop()
            try {
                const { mountPress } = await import('./press')
                if (disposed || !desktop.matches || !canvas.current || scene.current) return
                scene.current = mountPress(canvas.current, fallback)
                setReady(true)
            } catch { fallback() }
        }
        function reduce() { if (motion.matches) play(false) }
        motion.addEventListener('change', reduce)
        desktop.addEventListener('change', setup)
        void setup()
        return () => {
            disposed = true
            motion.removeEventListener('change', reduce)
            desktop.removeEventListener('change', setup)
            scene.current?.dispose()
            scene.current = null
        }
    }, [])
    useEffect(() => { scene.current?.play(playing) }, [playing, ready])
    const controls = [
        [playing ? 'Pause' : 'Play', playing ? Pause : Play, () => play(!playing)],
        ['Zoom out', Minus, () => scene.current?.move(0,0,-.12)],
        ['Zoom in', Plus, () => scene.current?.move(0,0,.12)],
        ['Reset view', RotateCcw, () => scene.current?.reset()],
    ] as const
    return <figure className="plate simulation">
        <div className="stage">
            {!ready && <Press />}
            <canvas ref={canvas} tabIndex={ready ? 0 : -1} aria-hidden={!ready}
                aria-label={t('Industrial press') + ' · ' + t('Drag to orbit or use arrow keys')}
                onPointerDown={e => e.currentTarget.setPointerCapture(e.pointerId)}
                onPointerMove={e => {
                    if (e.currentTarget.hasPointerCapture(e.pointerId))
                        scene.current?.move(-e.movementX*.009, e.movementY*.009)
                }}
                onKeyDown={e => {
                    const arrows: Record<string, [number, number]> = {
                        ArrowLeft: [-.16,0], ArrowRight: [.16,0], ArrowUp: [0,.12], ArrowDown: [0,-.12],
                    }
                    if (Object.hasOwn(arrows,e.key)) {
                        e.preventDefault()
                        scene.current?.move(...arrows[e.key])
                    }
                }} />
        </div>
        <figcaption>
            <div>01 / {t('Industrial press')}<small>{t(ready ? 'Illustrative simulation' : failed ? 'Static illustration' : 'Loading…')}</small>
                {ready && <small>{t('Drag to orbit or use arrow keys')}</small>}
            </div>
            {ready && <div className="scene-tools">{controls.map(([name, Icon, action]) =>
                <button key={name === 'Play' ? 'Pause' : name} aria-label={t(name)} title={t(name)} onClick={action}><Icon /></button>
            )}</div>}
        </figcaption>
    </figure>
}
