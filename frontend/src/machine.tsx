import { t } from './locale'
import { useState, type ReactNode } from 'react'

const steel = ['#a4adb0', '#596269', '#e1e4df']
const graphite = ['#41484b', '#242a2c', '#717c80']
const paint = ['#be3829', '#81251d', '#ea6750']

// Oblique projection. Boxes share a front plane with the face details.
function block(x: number, y: number, w: number, h: number, d: number, colors = steel) {
    return <g transform={`translate(${x} ${y})`}>
        <rect width={w} height={h} fill={colors[0]} />
        <path d={`M0 0l${d} ${-d*.58}h${w}L${w} 0Z`} fill={colors[2]} />
        <path d={`M${w} 0l${d} ${-d*.58}v${h}L${w} ${h}Z`} fill={colors[1]} />
    </g>
}

export function Press() {
    return <svg className="press" viewBox="0 0 480 390" fill="none" stroke="#24292b" strokeWidth="1.6" strokeLinejoin="round" aria-hidden="true">
        <path fill="#28292020" stroke="none" d="M38 298l118-68 302 80-116 73Z"/>
        <g transform="matrix(1 .21 0 1 76 -34)">
            {block(6,307,244,26,96,graphite)}
            {block(18,257,220,52,84)}
            {block(25,86,38,171,65)}
            {block(193,86,38,171,65)}
            {[40,207].map(x=><g key={x}>
                {block(x,110,11,138,5,graphite)}
                <path stroke="white" d={`M${x+3} 112v134`}/>
            </g>)}
            {block(20,243,216,15,81,graphite)}
            {block(78,226,105,12,46)}
            {block(106,96,47,72,31,graphite)}
            {block(115,147,28,40,15)}
            {block(66,179,124,23,48,paint)}
            {block(94,202,72,10,22,graphite)}
            {block(9,56,240,59,86)}
            {block(6,98,244,14,86,paint)}
            {block(82,21,92,25,40,graphite)}
            {block(96,7,65,12,25)}
            {block(249,129,51,82,19)}
            {block(256,138,36,26,3,graphite)}
            <path stroke="#e4ddc5" d="M261 146h16m-16 6h24"/>
            <circle cx="264" cy="177" r="5" fill="#41494c"/>
            <circle cx="283" cy="177" r="6" fill="#c43521"/>
            <path d="M263 191h22m-22 5h22M39 269h178v31H39z"/>
            {Array.from({length:9},(_,i)=><path key={i} strokeWidth="3" d={`M${91+i*9} 277v15`}/>)}
            <path d="M97 65h65v23H97z" fill="#252b2e"/>
            <text x="130" y="82" textAnchor="middle" stroke="none" fill="#fff6df" fontSize="16" fontWeight="900">F / M</text>
            {[21,65,194,237].map(x=><g key={x}>{[67,86,319].map(y=><circle key={y} cx={x} cy={y} r="3" fill="#e4e4dc"/>)}</g>)}
            {[0,1,2,3,4,5].map(i=><path key={i} d={`M${262+i*9} ${58-i*5.2}v22`} strokeWidth="4"/>)}
            <path d="M294 88v20q0 9-13 14M301 84v27q0 9-12 13" strokeWidth="4"/>
        </g>
    </svg>
}

export function Bearing() {
    return <svg className="bearing" viewBox="0 0 74 70" aria-hidden="true">
        <g transform="translate(37 32) rotate(-24) scale(1 .82)" fill="none">
            <circle cy="7" r="24" stroke="#404648" strokeWidth="14"/>
            <circle r="24" stroke="#9ea8ac" strokeWidth="15"/>
            <circle r="24" stroke="#343a3e" strokeWidth="9"/>
            {Array.from({length:12},(_,i)=><circle key={i} transform={`rotate(${30*i})`} cy="-24" r="3.6" fill="#eef0e9"/>)}
            <circle r="16" stroke="#262a2c" strokeWidth="2"/>
        </g>
    </svg>
}

const points = [
    ['Crosshead', 'Upper frame of the illustrated press.', 43, 18],
    ['Ram', 'Moving tool carrier above the bed.', 44, 46],
    ['Control station', 'Operator controls on the right of the drawing.', 74, 41],
    ['Bed', 'Lower support for the tooling.', 30, 67],
] as const

export function Inspector({ children }: { children: ReactNode }) {
    const [active, select] = useState(0)
    return <div className="inspector">
        <figure className="plate">
            <figcaption>{t("Fig. 01 / Example press · Illustration only")}</figcaption>
            <div className="pins">
                <Press />
                {points.map(([label,,x,y],i)=><button key={label} aria-label={t(label)} aria-pressed={active===i}
                    style={{left:x+'%',top:y+'%'}} onClick={()=>select(i)}>0{i+1}</button>)}
            </div>
            <div aria-live="polite"><strong>0{active+1} / {t(points[active][0])}</strong> {t(points[active][1])}</div>
        </figure>
        <section><h3>{t("Equipment record")}</h3>{children}</section>
    </div>
}
