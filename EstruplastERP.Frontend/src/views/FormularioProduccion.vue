<script setup lang="ts">
import { ref, onMounted, computed, watch, nextTick } from 'vue'
import HojaImpresion from '../components/HojaImpresion.vue'
import ListaProduccion from '../components/ListaProduccion.vue'
import { ProduccionAPI } from '@/services/produccionService'
import { useCalculosProduccion } from '@/composables/useCalculosProduccion';
import { useBorradorProduccion } from '@/composables/useBorradorProduccion';
import { useImpresionProduccion } from '@/composables/useImpresionProduccion';
import { useFiltrosProduccion } from '@/composables/useFiltrosProduccion';
import { useFazonProduccion } from '@/composables/useFazonProduccion';
import { useGuardadoProduccion } from '@/composables/useGuardadoProduccion';

interface Producto {
    id: number; nombre: string; codigoSku: string; esProductoTerminado: boolean;
    esGenerico: boolean; esFazon?: boolean; esMateriaPrima?: boolean; esScrap?: boolean; 
    categoriaInsumoId?: number; 
    largo: number; ancho: number; espesor: number; pesoEspecifico: number; color?: string;
    receta?: any[]; espesorMinimo?: number; espesorMaximo?: number; clienteId?: number;
    tipoMaterial?: string;
}

interface Cliente { 
    id: number; 
    razonSocial: string; 
    esFazon?: boolean; 
    limiteKilosPallet?: number; 
    LimiteKilosPallet?: number; 
}

const loading = ref(false);
const guardando = ref(false); 
const mutandoParaGuardar = ref(false); 

const productos = ref<Producto[]>([])
const listaInventarioCompleto = ref<any[]>([])
const listaTodasMateriasPrimas = ref<any[]>([])
const clientes = ref<Cliente[]>([])
const recetaDinamica = ref<any[]>([])
const stockFazonDetectado = ref<number | null>(null);
const listaLotesCliente = ref<any[]>([]); 
const loteFazonSeleccionadoId = ref<string | number>('');
const imprimiendoHistorial = ref(false);
const listaProduccionRef = ref<any>(null);
const limiteMinimo = ref(0);
const limiteMaximo = ref(0);
const mensaje = ref('');
const error = ref('');
const uiLlevaImpresion = ref(false);
const ocultarFormula = ref(false);
const idProduccionGenerada = ref(false); 
const cantidadPalletsUsuario = ref(1);
const notaPedidoSugerida = ref<string>('');

const tipoSalidaVisual = ref<'NORMAL' | 'NATURAL'>('NORMAL');
const emit = defineEmits(['guardado'])

const form = ref({
    productoTerminadoId: '' as string | number,
    clienteId: '' as string | number,
    numeroPedidoCliente: '',
    notaPedido: '',
    cantidad: 1,
    observacion: '',
    largo: 0, ancho: 0, espesor: 0, color: '' as string,
    conBrillo: false, 
    tipoBrillo: '777',
    porcBrillo: 10.00, 
    llevaFilm: false, tipoCorona: 'Ninguno',
    esGofrado: false,
    conEstearato: false, 
    esProductoColor: false, masterbatchId: '' as string | number, colorTexto: '',
    aditivoUV: false, porcentajeUv: 1.00, aditivoCaucho: false, porcentajeCaucho: 1.00,
    aditivoCarga: 0,
    merma: 8, 
    kilosTotales: 0,
    esConsolidado: false,
    esBobina: false,
    kilosPorBobina: 0,
    productoNombre: '',
    clienteNombre: '',
    porcentajeTolvaA: 0,
    porcentajeTolvaB: 0,
    porcentajeTolvaC: 0,
    tipoBlackout: 'SIMPLE'
})

const ultimoPedidoGuardado = ref({
    clienteId: '' as string | number,
    numeroPedidoCliente: '',
    notaPedido: ''
});
const mostrarOpcionMismoPedido = ref(false);

const usaCoextrusionCalculado = computed(() => recetaDinamica.value.some(r => r.extrusoraDestino === 'A' || r.extrusoraDestino === 'B' || r.extrusoraDestino === 'C'));

const porcentajesPorTolva = computed(() => {
    let sumas = { UNICA: 0, A: 0, B: 0, C: 0 };
    let tieneCoextrusion = false;

    recetaDinamica.value.forEach((r: any) => {
        const mpId = r.materiaPrimaId || r.id;
        const mpInfo = listaTodasMateriasPrimas.value.find(m => m.id === mpId) || listaInventarioCompleto.value.find(m => m.id === mpId);
        
        const catId = mpInfo ? Number(mpInfo.categoriaInsumoId || mpInfo.CategoriaInsumoId || 0) : 0;
        const nombreMaterial = mpInfo ? String(mpInfo.nombre || mpInfo.Nombre || '').toUpperCase() : '';
        const esCargaFisica = r.esCarga || nombreMaterial.includes('CARGA') || nombreMaterial.includes('CARBONATO') || nombreMaterial.includes('TIZA');

        const destino = r.extrusoraDestino || r.ExtrusoraDestino || 'UNICA';
        if (destino === 'A' || destino === 'B' || destino === 'C') tieneCoextrusion = true;

        if ((catId !== 3 && catId !== 5) || esCargaFisica) {
            if (destino === 'A') sumas.A += Number(r.cantidad || 0);
            else if (destino === 'B') sumas.B += Number(r.cantidad || 0);
            else if (destino === 'C') sumas.C += Number(r.cantidad || 0);
            else sumas.UNICA += Number(r.cantidad || 0);
        }
    });

    return {
        A: Math.round(sumas.A * 100) / 100,
        B: Math.round(sumas.B * 100) / 100,
        C: Math.round(sumas.C * 100) / 100,
        UNICA: Math.round(sumas.UNICA * 100) / 100,
        usaCoextrusion: tieneCoextrusion
    };
});

const errorBasePorcentaje = computed(() => {
    if (mutandoParaGuardar.value) return null;

    const p = porcentajesPorTolva.value;
    if (p.usaCoextrusion) {
        const errA = p.A > 0 && Math.abs(p.A - 100) > 0.5;
        const errB = p.B > 0 && Math.abs(p.B - 100) > 0.5;
        const errC = p.C > 0 && Math.abs(p.C - 100) > 0.5;
        if (errA || errB || errC) {
            let msj = [];
            if (errA) msj.push(`Tolva A (${p.A}%)`);
            if (errB) msj.push(`Tolva B (${p.B}%)`);
            if (errC) msj.push(`Tolva C (${p.C}%)`);
            return `Mezcla incompleta: ${msj.join(' / ')}. Cada tolva debe sumar 100%.`;
        }
        return null;
    } else {
        if (Math.abs(p.UNICA - 100) > 0.5 && recetaDinamica.value.length > 0) {
            return `La mezcla única suma ${p.UNICA}%. Debe sumar exactamente 100%.`;
        }
        return null;
    }
});

const porcentajeSoloBase = computed(() => errorBasePorcentaje.value ? 0 : 100);

const productoSeleccionado = computed(() => productos.value.find(p => p.id === Number(form.value.productoTerminadoId)) || null);
const clienteSeleccionado = computed(() => clientes.value.find(c => c.id === Number(form.value.clienteId)) || null);
const densidadPT = computed(() => productoSeleccionado.value?.pesoEspecifico || 1.1);

const esProductoBlackout = computed(() => {
    return productoSeleccionado.value && String(productoSeleccionado.value.nombre || '').toUpperCase().includes('BLACKOUT');
});

const { factorMerma } = useCalculosProduccion(form, recetaDinamica, productoSeleccionado);
const kilosCalculados = computed(() => form.value.kilosTotales);

const kilosEstearato = computed(() => {
    let kilosBase = Number(form.value.kilosTotales);
    if (isNaN(kilosBase) || kilosBase <= 0) kilosBase = Number(kilosCalculados.value);
    return kilosBase * 0.0008;
});

const { 
    borradorDisponible, revisarBorrador, recuperarBorrador, descartarBorrador, limpiarBorrador
} = useBorradorProduccion(form, recetaDinamica, mensaje);

const { 
    listaMasterbatches, idCristal555, mostrarCajaColor, colorFinalParaPDF,
    clienteTieneFazonActivo, clientesHabilitados, medidasBloqueadas, espesorValido,
    listaProductosDisponibles, materiasPrimasLimpias, insumosSinStock, hayBloqueoDeStock
} = useFiltrosProduccion(
    form, recetaDinamica, productos, clientes, listaTodasMateriasPrimas, 
    listaInventarioCompleto, productoSeleccionado, clienteSeleccionado, 
    kilosCalculados, factorMerma, limiteMinimo, limiteMaximo
);

const todosLosMasterbatches = computed(() => {
    return listaTodasMateriasPrimas.value
        .filter(mp => 
            Number(mp.categoriaInsumoId || mp.CategoriaInsumoId) === 2 || 
            String(mp.nombre).toUpperCase().includes('MASTERBATCH') || 
            String(mp.nombre).toUpperCase().includes('MB ') ||
            String(mp.nombre).toUpperCase().includes('COLOR ')
        )
        .sort((a, b) => (a.nombre || '').localeCompare(b.nombre || ''));
});

const productosDropdownOrdenados = computed(() => {
    if (!listaProductosDisponibles.value) return [];
    return [...listaProductosDisponibles.value].sort((a, b) => {
        const aFazon = a.esFazon ? 1 : 0;
        const bFazon = b.esFazon ? 1 : 0;
        if (aFazon !== bFazon) return aFazon - bFazon; 
        return (a.nombre || '').localeCompare(b.nombre || '');
    });
});

const getCategoriaId = (idMp: number) => {
    const mp = listaTodasMateriasPrimas.value.find(m => m.id === idMp) || listaInventarioCompleto.value.find(m => m.id === idMp);
    if (!mp) return 5;
    
    const catId = Number(mp.categoriaInsumoId || mp.CategoriaInsumoId || 0);
    if (catId > 0 && catId !== 5) return catId;

    const nombre = String(mp.nombre || mp.Nombre || '').toUpperCase();
    if (nombre.includes('MOLIDO') || nombre.includes('SCRAP') || mp.esScrap || mp.EsScrap) return 4;
    if (nombre.includes('MB ') || nombre.includes('MASTER') || nombre.includes('COLOR')) return 2;
    if (nombre.includes('ADITIVO') || nombre.includes('UV') || nombre.includes('BRILLO')) return 3;
    if (nombre.includes('BASE') || mp.esMateriaPrima || mp.EsMateriaPrima) return 1;
    
    return 5;
};

const recalcularMatrizYProporciones = () => {
    if (mutandoParaGuardar.value || imprimiendoHistorial.value) return;
    if (!recetaDinamica.value || recetaDinamica.value.length === 0) return;

    const isGenericColor = (r: any) => {
        if (r.agregadoPorCajaColor) return true;
        if (getCategoriaId(Number(r.materiaPrimaId || r.id)) === 2) return true;
        const n = String(r.nombreInsumo || r.nombreMateriaPrima || '').toUpperCase();
        return n.includes('COLOR') || n.includes('MB ') || n.includes('MASTER') || n.includes('PIGMENTO');
    };

    const quiereColor = (mostrarCajaColor.value || form.value.esProductoColor || esProductoBlackout.value) && tipoSalidaVisual.value !== 'NATURAL';

    // 1. GESTIÓN DEL COLOR Y BLACKOUT
    if (form.value.masterbatchId && quiereColor) {
        // 🚀 CORRECCIÓN CRÍTICA: Convertir ambos a Number() para que no falle el comparador
        const mpColorElegido = listaTodasMateriasPrimas.value.find(m => Number(m.id) === Number(form.value.masterbatchId));
        
        if (mpColorElegido) {
            let porcBase = 2;
            if (esProductoBlackout.value) {
                porcBase = form.value.tipoBlackout === 'DOBLE' ? 10 : 5;
            }

            let itemColorBase = recetaDinamica.value.find(isGenericColor);
            
            if (itemColorBase) {
                // Sobreescribe el color de la BD con el que elegiste en el selector
                itemColorBase.materiaPrimaId = mpColorElegido.id;
                itemColorBase.nombreInsumo = mpColorElegido.nombre;
                itemColorBase.densidad = mpColorElegido.pesoEspecifico || 1.1;
                itemColorBase.agregadoPorCajaColor = true;
                
                if (esProductoBlackout.value) {
                    itemColorBase.cantidadOriginal = porcBase;
                } else if (Number(itemColorBase.cantidadOriginal || 0) === 0) {
                    itemColorBase.cantidadOriginal = 2;
                }
            } else {
                const itemVirgen = recetaDinamica.value.find(r => getCategoriaId(Number(r.materiaPrimaId || r.id)) === 1);
                const destinoIdeal = itemVirgen ? String(itemVirgen.extrusoraDestino || 'UNICA').toUpperCase() : 'UNICA';
                recetaDinamica.value.push({
                    id: 'color_caja_' + Date.now(),
                    materiaPrimaId: mpColorElegido.id,
                    nombreInsumo: mpColorElegido.nombre,
                    cantidadOriginal: porcBase, 
                    cantidad: porcBase.toFixed(2), 
                    densidad: mpColorElegido.pesoEspecifico || 1.1,
                    agregadoPorCajaColor: true,
                    extrusoraDestino: destinoIdeal,
                    esOriginal: false,
                    clienteId: mpColorElegido.clienteId || 0
                });
            }
        }
    } else {
        recetaDinamica.value = recetaDinamica.value.filter(r => {
            if (isGenericColor(r)) {
                if (r.esOriginal) {
                    r.cantidad = "0.00";
                    r.nombreInsumo = "SIN COLOR (APAGADO)";
                    return true;
                }
                return false; 
            }
            return true;
        });
    }

    const tolvas = ['UNICA', 'A', 'B', 'C'];
    
    tolvas.forEach(tolva => {
        const itemsTolva = recetaDinamica.value.filter(r => String(r.extrusoraDestino || 'UNICA').toUpperCase() === tolva);
        if (itemsTolva.length === 0) return;

        const colores = itemsTolva.filter(r => isGenericColor(r) && tipoSalidaVisual.value !== 'NATURAL');
        const invasores = itemsTolva.filter(r => getCategoriaId(Number(r.materiaPrimaId || r.id)) === 4);
        const matriz = itemsTolva.filter(r => getCategoriaId(Number(r.materiaPrimaId || r.id)) !== 4 && !isGenericColor(r));

        let sumaColor = 0;
        colores.forEach(c => {
            c.cantidad = Number(c.cantidadOriginal || 2).toFixed(2);
            sumaColor += Number(c.cantidad);
        });

        // 🚀 LÓGICA DE INVASORES (MOLIDOS Y FAZÓN)
        let sumaInvasoresFinal = 0;
        
        if (invasores.length > 0) {
            const manuales = invasores.filter(inv => !inv.esOriginal);
            const originales = invasores.filter(inv => inv.esOriginal);

            let sumaManuales = manuales.reduce((acc, inv) => acc + Number(inv.cantidadOriginal || 0), 0);
            
            if (sumaManuales >= (100 - sumaColor)) {
                const factor = (100 - sumaColor) / sumaManuales;
                manuales.forEach(inv => inv.cantidad = (Number(inv.cantidadOriginal) * factor).toFixed(2));
                originales.forEach(inv => inv.cantidad = "0.00");
            } else {
                manuales.forEach(inv => inv.cantidad = Number(inv.cantidadOriginal).toFixed(2));
                
                let espacioRestante = 100 - sumaColor - sumaManuales;
                let sumaOriginales = originales.reduce((acc, inv) => acc + Number(inv.cantidadOriginal || 0), 0);

                if (sumaOriginales > espacioRestante) {
                    const factor = espacioRestante / sumaOriginales;
                    originales.forEach(inv => inv.cantidad = (Number(inv.cantidadOriginal) * factor).toFixed(2));
                } else if (matriz.length === 0 && originales.length > 0) {
                    const factorRebote = espacioRestante / (sumaOriginales || 1);
                    originales.forEach(inv => inv.cantidad = (Number(inv.cantidadOriginal) * factorRebote).toFixed(2));
                } else {
                    originales.forEach(inv => inv.cantidad = Number(inv.cantidadOriginal).toFixed(2));
                }
            }

            invasores.forEach(inv => sumaInvasoresFinal += Number(inv.cantidad));
        }

        // 🚀 LÓGICA DE MATRIZ (VIRGEN Y ADITIVOS COMO COMODÍN)
        const espacioLibreParaMatriz = Math.max(0, 100 - sumaColor - sumaInvasoresFinal);

        if (matriz.length > 0) {
            let sumaDependientes = 0;
            const bases = matriz.filter(r => getCategoriaId(Number(r.materiaPrimaId || r.id)) === 1);
            const dependientes = matriz.filter(r => getCategoriaId(Number(r.materiaPrimaId || r.id)) !== 1);

            dependientes.forEach(dep => {
                dep.cantidad = Number(dep.cantidadOriginal || 0).toFixed(2);
                sumaDependientes += Number(dep.cantidad);
            });

            if (bases.length > 0) {
                const restoParaBase = Math.max(0, espacioLibreParaMatriz - sumaDependientes);
                let sumaBasesOrig = bases.reduce((acc, b) => acc + Number(b.cantidadOriginal || 0), 0);
                
                if (sumaBasesOrig > 0) {
                    bases.forEach(b => {
                        const peso = Number(b.cantidadOriginal || 0) / sumaBasesOrig;
                        b.cantidad = (restoParaBase * peso).toFixed(2);
                    });
                } else {
                    if (bases[0]) bases[0].cantidad = restoParaBase.toFixed(2);
                }
            }
        }
    });
};

const recetaConExtrasParaVista = computed(() => {
    const formAny = form.value as any; 
    const kilosNetos = Number(form.value.kilosTotales || formAny.kilosEstimados || formAny.kilos || 1);
    const desp = Number(form.value.merma || formAny.desperdicio || 8);
    const kilosBrutos = kilosNetos * (1 + (desp / 100)); 

    let listaFinal: any[] = [];

    if (imprimiendoHistorial.value) {
        listaFinal = recetaDinamica.value.map(r => {
            const rAny = r as any; 
            const porcentaje = Number(r.cantidad || rAny.porcentaje || 0);
            const kFijo = (kilosBrutos * porcentaje) / 100;
            return { ...r, cantidad: porcentaje.toFixed(2), kilosFijos: kFijo.toFixed(2) };
        });
    } else {
        listaFinal = recetaDinamica.value
            .filter(r => {
                const n = (r.nombreInsumo || '').toUpperCase();
                return !n.includes('ESTEARATO') && !n.includes('BRILLO') && !n.includes('CRISTAL') && !n.includes('UV') && !n.includes('CAUCHO') && !n.includes('CARGA') && !n.includes('CARBONATO') && !n.includes('TIZA');
            }).map(r => ({ ...r })); 

        const usaCoextrusion = usaCoextrusionCalculado.value;
        const porcA = usaCoextrusion ? Number(form.value.porcentajeTolvaA) : 100;
        const porcB = usaCoextrusion ? Number(form.value.porcentajeTolvaB) : 100;
        const porcC = usaCoextrusion ? Number(form.value.porcentajeTolvaC) : 100;

        const kilosCapaA = kilosBrutos * (porcA / 100);
        const kilosMasaB = kilosBrutos * (porcB / 100);
        const kilosCapaC = kilosBrutos * (porcC / 100);

        const tolvaCapa = usaCoextrusion ? 'A' : 'UNICA';
        const tolvaMasa = usaCoextrusion ? 'B' : 'UNICA';

        const cargaPorc = Number(form.value.aditivoCarga || 0);
        if (cargaPorc > 0) {
            listaFinal.forEach(r => {
                const destino = r.extrusoraDestino || 'UNICA';
                if (destino === tolvaMasa) r.cantidad = (Number(r.cantidad || 0) * ((100 - cargaPorc) / 100)).toFixed(2);
            });
        }

        listaFinal.forEach(r => {
            const destino = r.extrusoraDestino || 'UNICA';
            let kilosDeLaTolva = kilosBrutos;
            if (destino === 'A') kilosDeLaTolva = kilosCapaA;
            if (destino === 'B') kilosDeLaTolva = kilosMasaB;
            if (destino === 'C') kilosDeLaTolva = kilosCapaC;
            r.kilosFijos = ((kilosDeLaTolva * Number(r.cantidad)) / 100).toFixed(2);
        });

        const buscarInsumoDb = (keywords: string[]) => {
            return listaTodasMateriasPrimas.value.find(mp => keywords.some(kw => (mp.nombre || '').toUpperCase().includes(kw))) 
                || listaInventarioCompleto.value.find(mp => keywords.some(kw => (mp.nombre || '').toUpperCase().includes(kw)));
        };

        const est = buscarInsumoDb(['ESTEARATO']);
        if (est && kilosEstearato.value > 0) {
            listaFinal.push({ id: 'estearato-fijo', materiaPrimaId: est.id, nombreInsumo: `🧪 ${est.nombre}`, densidad: est.pesoEspecifico || 1, esEstearato: true, cantidad: 0.08, kilosFijos: kilosEstearato.value.toFixed(2), extrusoraDestino: tolvaMasa });
        }
        
        if (form.value.conBrillo && form.value.porcBrillo > 0) {
            const kwBrillo = form.value.tipoBrillo === '555' ? '555' : '777';
            let mpBrillo = buscarInsumoDb([`CRISTAL ${kwBrillo}`, `BRILLO ${kwBrillo}`, 'CRISTAL', 'BRILLO']);
            if (mpBrillo) {
                const kAditivo = ((tolvaCapa === 'A' ? kilosCapaA : kilosBrutos) * form.value.porcBrillo / 100).toFixed(2);
                listaFinal.push({ id: 'brillo-fijo', materiaPrimaId: mpBrillo.id, nombreInsumo: `✨ ${mpBrillo.nombre}`, densidad: mpBrillo.pesoEspecifico || 1, cantidad: form.value.porcBrillo, kilosFijos: kAditivo, extrusoraDestino: tolvaCapa });
            }
        }

        if (form.value.aditivoUV && form.value.porcentajeUv > 0) {
            const mpUV = buscarInsumoDb(['UV']);
            if (mpUV) {
                const kAditivo = ((tolvaCapa === 'A' ? kilosCapaA : kilosBrutos) * form.value.porcentajeUv / 100).toFixed(2);
                listaFinal.push({ id: 'uv-fijo', materiaPrimaId: mpUV.id, nombreInsumo: `☀️ ${mpUV.nombre}`, densidad: mpUV.pesoEspecifico || 1, cantidad: form.value.porcentajeUv, kilosFijos: kAditivo, extrusoraDestino: tolvaCapa });
            }
        }
        
        if (form.value.aditivoCaucho && form.value.porcentajeCaucho > 0) {
            const mpCaucho = buscarInsumoDb(['CAUCHO']);
            if (mpCaucho) {
                const kAditivo = ((tolvaMasa === 'B' ? kilosMasaB : kilosBrutos) * form.value.porcentajeCaucho / 100).toFixed(2);
                listaFinal.push({ id: 'caucho-fijo', materiaPrimaId: mpCaucho.id, nombreInsumo: `🚜 ${mpCaucho.nombre}`, densidad: mpCaucho.pesoEspecifico || 1, cantidad: form.value.porcentajeCaucho, kilosFijos: kAditivo, extrusoraDestino: tolvaMasa });
            }
        }

        if (cargaPorc > 0) {
            const mpCarga = buscarInsumoDb(['CARGA', 'CARBONATO', 'TIZA']);
            if (mpCarga) {
                const kAditivo = ((tolvaMasa === 'B' ? kilosMasaB : kilosBrutos) * cargaPorc / 100).toFixed(2);
                listaFinal.push({ id: 'carga-fija', materiaPrimaId: mpCarga.id, nombreInsumo: `🪨 ${mpCarga.nombre}`, densidad: mpCarga.pesoEspecifico || 1, cantidad: cargaPorc, kilosFijos: kAditivo, extrusoraDestino: tolvaMasa });
            }
        }
    }

    const esVirgen = (r: any) => {
        const n = String(r.nombreInsumo || r.nombreMateriaPrima || '').toUpperCase();
        if (n.includes('TUTI') || n.includes('MOLIDO') || n.includes('SCRAP') || n.includes('RECUPERADO')) return false;
        if (r.esBase) return true;
        const mpId = Number(r.materiaPrimaId || r.id);
        const mpMaestra = listaTodasMateriasPrimas.value.find((m: any) => m.id === mpId) || listaInventarioCompleto.value.find((m: any) => m.id === mpId);
        if (mpMaestra && Number(mpMaestra.categoriaInsumoId || mpMaestra.CategoriaInsumoId) === 1) return true;
        return n.includes('PAI') || n.includes('ALTO IMPACTO') || n.includes('PEAD') || n.includes('ABS') || n.includes('POLIPROPILENO') || n.includes('PP ') || n.includes('FREON');
    };

    const tolvasPresentes = [...new Set(listaFinal.map(r => r.extrusoraDestino || 'UNICA'))];
    
    tolvasPresentes.forEach(tolva => {
        const itemsTolva = listaFinal.filter(r => (r.extrusoraDestino || 'UNICA') === tolva);
        
        let kilosVirgenTolva = 0;
        itemsTolva.forEach(r => { if (esVirgen(r)) kilosVirgenTolva += Number(r.kilosFijos || 0); });

        if (kilosVirgenTolva > 0) {
            let virgenRedondeado = Math.floor(kilosVirgenTolva / 25) * 25;
            if (virgenRedondeado < 25) virgenRedondeado = 25; 

            const factorEscala = virgenRedondeado / kilosVirgenTolva;

            itemsTolva.forEach(r => {
                r.kilosFijos = (Number(r.kilosFijos || 0) * factorEscala).toFixed(2);
            });
        }
    });

    return listaFinal.map(r => {
        let nombreMostrar = r.nombreInsumo || '';
        const idCli = Number(r.clienteId || 0);
        
        if (idCli > 1) {
            const cli = clientes.value.find(c => c.id === idCli);
            if (cli && !nombreMostrar.includes('(DE ')) {
                nombreMostrar = `${nombreMostrar} (DE ${cli.razonSocial.toUpperCase()})`;
            }
        }

        return { 
            ...r, 
            nombreInsumo: nombreMostrar,
            cantidad: Number(r.cantidad || 0).toFixed(2), 
            kilosFijos: Number(r.kilosFijos || 0).toFixed(2) 
        };
    });
});


const onAgregarInsumo = (insumo: any) => {
    const idMp = Number(insumo.id);
    const destino = insumo.extrusoraDestino || 'UNICA';
    
    const mp = listaTodasMateriasPrimas.value.find(m => m.id === idMp) || listaInventarioCompleto.value.find(m => m.id === idMp);
    const n = String(mp ? (mp.nombre || mp.Nombre) : '').toUpperCase();
    const cant = Number(insumo.porcentaje);

    if (n.includes('CARGA') || n.includes('CARBONATO') || n.includes('TIZA')) {
        form.value.aditivoCarga = cant; return;
    }
    if (n.includes('UV')) {
        form.value.aditivoUV = true; form.value.porcentajeUv = cant; return;
    }
    if (n.includes('CAUCHO')) {
        form.value.aditivoCaucho = true; form.value.porcentajeCaucho = cant; return;
    }
    if (n.includes('BRILLO') || n.includes('CRISTAL')) {
        form.value.conBrillo = true; form.value.porcBrillo = cant;
        form.value.tipoBrillo = n.includes('555') ? '555' : '777'; return;
    }

    const index = recetaDinamica.value.findIndex(r => Number(r.materiaPrimaId) === idMp && (r.extrusoraDestino || 'UNICA') === destino);
    
    if (index !== -1 && recetaDinamica.value[index]) {
        recetaDinamica.value[index].cantidadOriginal = cant;
    } else {
        // 🚀 MEJORA: Etiquetar dueño del material en agregados manuales
        let idDuenioReal = 0;
        if (mp) idDuenioReal = Number(mp.clienteId || mp.ClienteId || 0);

        recetaDinamica.value.push({
            id: 'extra_' + Date.now(),
            materiaPrimaId: idMp,
            nombreInsumo: mp ? (mp.nombre || mp.Nombre) : 'Insumo',
            cantidadOriginal: cant,
            cantidad: cant.toFixed(2),
            densidad: mp ? (mp.pesoEspecifico || 1.1) : 1.1,
            extrusoraDestino: destino,
            esOriginal: false,
            clienteId: idDuenioReal
        });
    }
    recalcularMatrizYProporciones(); 
};

const onQuitarInsumo = (idInsumo: number) => {
    const index = recetaDinamica.value.findIndex(r => Number(r.materiaPrimaId) === Number(idInsumo) || r.id === idInsumo);
    if (index !== -1) {
        recetaDinamica.value.splice(index, 1);
        recalcularMatrizYProporciones(); 
    }
};

const onActualizarReceta = () => { recalcularMatrizYProporciones(); };

const { 
    detectarMaterial, actualizarRecetaFazonConCliente, alCambiarLoteFazon, aplicarLoteFazonAReceta 
} = useFazonProduccion(
    recetaDinamica, listaInventarioCompleto, listaTodasMateriasPrimas,
    listaLotesCliente, loteFazonSeleccionadoId, stockFazonDetectado, 
    clienteTieneFazonActivo, recalcularMatrizYProporciones 
);

const { 
    limpiarFormulario, registrarProduccion, cargarNotaPedidoSugerida, aplicarNotaPedidoSugerida 
} = useGuardadoProduccion(
    form, recetaDinamica, notaPedidoSugerida, mensaje, error, guardando, 
    idProduccionGenerada, porcentajeSoloBase, espesorValido, limiteMinimo, 
    limiteMaximo, kilosCalculados, colorFinalParaPDF, listaProduccionRef, 
    limpiarBorrador, emit
);

const { imprimirDesdeHistorial, imprimirLoteOPsDesdeHistorial } = useImpresionProduccion(
    form, recetaDinamica, ocultarFormula, imprimiendoHistorial, cantidadPalletsUsuario,
    mensaje, error, loading, listaProduccionRef, recalcularMatrizYProporciones, 
    limpiarFormulario, listaInventarioCompleto 
);

async function CargarProductosFiltrados(clienteId: number | string = '') {
    try {
        const cid = clienteId ? clienteId : '';
        productos.value = await ProduccionAPI.obtenerProductos(cid);
        if (form.value.productoTerminadoId) {
            const estaEnLista = listaProductosDisponibles.value.some(p => p.id === Number(form.value.productoTerminadoId));
            if (!estaEnLista) {
                form.value.productoTerminadoId = '';
                recetaDinamica.value = [];
            }
        }
    } catch (e) { console.error(e); }
}

async function CargarDatosProductos(id: number) {
    if (!id || imprimiendoHistorial.value) return; 
    try {
        const prod = await ProduccionAPI.obtenerProductoPorId(id);

        if (prod.receta && Array.isArray(prod.receta) && prod.receta.length > 0) {
            const tieneA = prod.receta.some((r: any) => (r.extrusoraDestino || 'UNICA') === 'A');
            const tieneB = prod.receta.some((r: any) => (r.extrusoraDestino || 'UNICA') === 'B');
            const tieneC = prod.receta.some((r: any) => (r.extrusoraDestino || 'UNICA') === 'C');

            if (tieneA && tieneB && !tieneC) {
                form.value.porcentajeTolvaA = 20; form.value.porcentajeTolvaB = 80; form.value.porcentajeTolvaC = 0;
            } else if (tieneA && tieneB && tieneC) {
                form.value.porcentajeTolvaA = 10; form.value.porcentajeTolvaB = 80; form.value.porcentajeTolvaC = 10;
            } else {
                form.value.porcentajeTolvaA = 100; form.value.porcentajeTolvaB = 0; form.value.porcentajeTolvaC = 0;
            }

            form.value.aditivoCarga = 0;
            form.value.conBrillo = false;
            form.value.porcBrillo = 0;
            form.value.aditivoUV = false;
            form.value.porcentajeUv = 0;
            form.value.aditivoCaucho = false;
            form.value.porcentajeCaucho = 0;
            form.value.tipoBlackout = 'SIMPLE';

            const nuevaReceta: any[] = [];

            prod.receta.forEach((r: any) => {
                const mpId = r.materiaPrimaId || r.id;
                const mp = listaTodasMateriasPrimas.value.find(m => m.id === mpId) || listaInventarioCompleto.value.find(m => m.id === mpId);
                const idDuenioReal = mp ? Number(mp.clienteId || mp.ClienteId || 0) : Number(r.clienteId || 0);
                const destino = r.extrusoraDestino || r.ExtrusoraDestino || 'UNICA';
                
                const n = String(r.nombreInsumo || r.nombreMateriaPrima || mp?.nombre || '').toUpperCase();
                const cant = Number(r.cantidad || r.porcentaje || 0);
                const catId = mp ? Number(mp.categoriaInsumoId || mp.CategoriaInsumoId || 0) : 0;

                if (n.includes('CARGA') || n.includes('CARBONATO') || n.includes('TIZA')) {
                    form.value.aditivoCarga = cant;
                } else if (n.includes('UV')) {
                    form.value.aditivoUV = true; form.value.porcentajeUv = cant;
                } else if (n.includes('CAUCHO')) {
                    form.value.aditivoCaucho = true; form.value.porcentajeCaucho = cant;
                } else if (n.includes('BRILLO') || n.includes('CRISTAL')) {
                    form.value.conBrillo = true; form.value.porcBrillo = cant;
                    form.value.tipoBrillo = n.includes('555') ? '555' : '777';
                } else if (n.includes('ESTEARATO')) {
                    form.value.conEstearato = true;
                } else {
                    // 🚀 NUEVO: Vincular el masterbatch de la BD al selector para que no quede vacío
                    if (catId === 2 || n.includes('MB ') || n.includes('MASTER') || n.includes('COLOR')) {
                        form.value.masterbatchId = mpId;
                    }

                    nuevaReceta.push({
                        id: r.id || Math.random(),
                        materiaPrimaId: mpId,
                        nombreInsumo: r.nombreInsumo || r.nombreMateriaPrima || mp?.nombre,
                        cantidad: cant.toFixed(2),
                        densidad: r.densidad || r.pesoEspecifico || 1.1,
                        clienteId: idDuenioReal,
                        extrusoraDestino: destino,
                        cantidadOriginal: cant, 
                        esOriginal: true 
                    });
                }
            });

            recetaDinamica.value = nuevaReceta;
            recalcularMatrizYProporciones();
        }

        const nombreProd = (prod.nombre || '').toUpperCase();
        form.value.esBobina = nombreProd.includes('BOBINA') || nombreProd.includes('ROLLO');

        if (form.value.esBobina) {
            form.value.largo = 0;
            form.value.kilosPorBobina = Number(prod.kilos || prod.peso || prod.pesoEstimado || form.value.kilosPorBobina || 0);
        } else {
            form.value.largo = Number(prod.largo || prod.Largo || 0);
        }

        form.value.ancho = Number(prod.ancho || prod.Ancho || 0);
        form.value.espesor = Number(prod.espesor || prod.Espesor || 0);

        limiteMinimo.value = Number(prod.espesorMinimo || prod.EspesorMinimo || 0);
        limiteMaximo.value = Number(prod.espesorMaximo || prod.EspesorMaximo || 0);

    } catch (e) { console.error("Error cargando datos maestros:", e); }
}

watch(mostrarCajaColor, (v) => { if (!v) form.value.masterbatchId = ''; });

watch(() => form.value.porcentajeTolvaA, (newVal) => {
    if (!usaCoextrusionCalculado.value || imprimiendoHistorial.value) return;
    const a = Number(newVal) || 0;
    const c = Number(form.value.porcentajeTolvaC) || 0;
    form.value.porcentajeTolvaB = Math.max(0, 100 - a - c);
});

watch(() => form.value.porcentajeTolvaC, (newVal) => {
    if (!usaCoextrusionCalculado.value || imprimiendoHistorial.value) return;
    const c = Number(newVal) || 0;
    const a = Number(form.value.porcentajeTolvaA) || 0;
    form.value.porcentajeTolvaB = Math.max(0, 100 - a - c);
});

const cargarLotesFazonSeguro = async () => {
    if (!form.value.clienteId || !form.value.productoTerminadoId) {
        listaLotesCliente.value = [];
        loteFazonSeleccionadoId.value = '';
        return;
    }
    const prodFinal = productos.value.find(p => p.id === Number(form.value.productoTerminadoId));
    if (prodFinal) await actualizarRecetaFazonConCliente(Number(form.value.clienteId), prodFinal);
};

watch(() => form.value.clienteId, async (nuevoCli) => {
    if (nuevoCli) {
        await CargarProductosFiltrados(nuevoCli);
        await cargarLotesFazonSeguro();
    } else {
        listaLotesCliente.value = [];
        loteFazonSeleccionadoId.value = '';
    }
});

watch(() => form.value.productoTerminadoId, async (nuevoProdId) => {
    if (form.value.esConsolidado) return;
    form.value.merma = 8;
    tipoSalidaVisual.value = 'NORMAL';
    
    if (!imprimiendoHistorial.value) {
        form.value.largo = 0;
        form.value.kilosPorBobina = 0;
    }
    
    if (nuevoProdId && !imprimiendoHistorial.value) {
        await CargarDatosProductos(Number(nuevoProdId)); 
        await nextTick();
        if (listaInventarioCompleto.value && listaInventarioCompleto.value.length > 0) {
            await cargarLotesFazonSeguro();
        }
    } else if (!nuevoProdId) {
        recetaDinamica.value = [];
        listaLotesCliente.value = [];
        loteFazonSeleccionadoId.value = '';
    }
});

watch(
    [
        () => form.value.masterbatchId, () => form.value.aditivoCarga, 
        () => form.value.porcBrillo, 
        () => form.value.aditivoUV, () => form.value.porcentajeUv, 
        () => form.value.aditivoCaucho, () => form.value.porcentajeCaucho,
        () => form.value.conBrillo, () => form.value.tipoBrillo,
        () => form.value.tipoBlackout,
        tipoSalidaVisual 
    ],
    () => {
        if (imprimiendoHistorial.value || mutandoParaGuardar.value) return;
        recalcularMatrizYProporciones();
    }
);

watch(() => form.value.espesor, (v) => { 
    if (v < 1 && !imprimiendoHistorial.value && !form.value.productoTerminadoId) form.value.conBrillo = false; 
});
watch(() => form.value.conBrillo, (v) => { if (!v) form.value.llevaFilm = false; });

// 🚀 REACTIVIDAD GEOMÉTRICA INSTANTÁNEA (En el navegador)
watch(
    [ () => form.value.ancho, () => form.value.espesor, () => form.value.kilosPorBobina, () => densidadPT.value, () => form.value.esBobina ], 
    () => {
        const isBobina = String(form.value.esBobina) === 'true';
        const kBob = Number(form.value.kilosPorBobina) || 0;
        const anc = Number(form.value.ancho) || 0;
        const esp = Number(form.value.espesor) || 0;
        const den = Number(densidadPT.value) || 1.1;

        if (isBobina && anc > 0 && esp > 0 && den > 0 && kBob > 0) {
            const largoDespejado = (kBob * 1000000) / (anc * esp * den);
            form.value.largo = Math.round(largoDespejado);
        }
    }, 
    { immediate: true }
);

watch(
    [ () => form.value.largo, () => form.value.ancho, () => form.value.espesor, () => form.value.cantidad, () => form.value.esBobina, () => form.value.kilosPorBobina ], 
    () => {
        if (!form.value.esConsolidado && !imprimiendoHistorial.value) {
            const isBobina = String(form.value.esBobina) === 'true';
            const cant = Number(form.value.cantidad) || 1;

            if (isBobina) {
                const kBob = Number(form.value.kilosPorBobina) || 0;
                form.value.kilosTotales = Number((kBob * cant).toFixed(2));
            } else {
                const lrg = Number(form.value.largo) || 0;
                const anc = Number(form.value.ancho) || 0;
                const esp = Number(form.value.espesor) || 0;
                const den = Number(densidadPT.value) || 1.1;

                if (lrg > 0 && anc > 0 && esp > 0) {
                    const mm3 = lrg * anc * esp;
                    const pesoUnaPiezaKg = (mm3 * den) / 1000000;
                    form.value.kilosTotales = Number((pesoUnaPiezaKg * cant).toFixed(2));
                } else {
                    form.value.kilosTotales = 0;
                }
            }
        }
    }, 
    { immediate: true }
);

watch(
    [() => form.value.kilosTotales, () => form.value.clienteId], 
    ([kilos]) => {
        const cliente = clienteSeleccionado.value;
        const limiteVal = cliente?.limiteKilosPallet || cliente?.LimiteKilosPallet;
        const limite = (limiteVal && Number(limiteVal) > 0) ? Number(limiteVal) : 1000;
                        
        if (Number(kilos) > limite) {
            cantidadPalletsUsuario.value = Math.ceil(Number(kilos) / limite);
        } else {
            cantidadPalletsUsuario.value = 1;
        }
    },
    { immediate: true }
);

watch(imprimiendoHistorial, (estaImprimiendo) => {
    if (!estaImprimiendo && recetaDinamica.value.length > 0 && !form.value.esConsolidado) {
        recalcularMatrizYProporciones(); 
    }
});

onMounted(async () => {
    try {
        loading.value = true;
        
        const [resProd, resCli, resInv] = await Promise.all([
            ProduccionAPI.obtenerProductos(),
            ProduccionAPI.obtenerClientes(),
            ProduccionAPI.obtenerInventarioCompleto()
        ]);
        
        if (Array.isArray(resProd)) {
            productos.value = resProd.sort((a, b) => (a.nombre || '').localeCompare(b.nombre || ''));
            listaTodasMateriasPrimas.value = productos.value.filter(p => p.esMateriaPrima);
        }
        if (Array.isArray(resCli)) {
            clientes.value = resCli.sort((a, b) => (a.razonSocial || '').localeCompare(b.razonSocial || ''));
        }
        if (Array.isArray(resInv)) {
            listaInventarioCompleto.value = resInv;
        }

        revisarBorrador();
    } catch (e) {
        console.error("Error inicializando producción:", e);
    } finally {
        loading.value = false;
    }

    await cargarNotaPedidoSugerida();
});

const procesarGuardado = async () => {
    if (guardando.value) return; 
    error.value = ''; 
    mostrarOpcionMismoPedido.value = false; 
    
    mutandoParaGuardar.value = true;
    
    // 🚀 MEJORA: Añadir el nivel de Blackout a las observaciones si no está ya
    if (esProductoBlackout.value) {
        const obsActual = form.value.observacion || '';
        const tagBlackout = `[BLACKOUT ${form.value.tipoBlackout}]`;
        if (!obsActual.includes(tagBlackout)) {
            form.value.observacion = obsActual ? `${tagBlackout} ${obsActual}` : tagBlackout;
        }
    }

    const copiaProfundaOriginal = JSON.parse(JSON.stringify(recetaDinamica.value));
    const usaCoextrusion = usaCoextrusionCalculado.value;
    const tolvaCapa = usaCoextrusion ? 'A' : 'UNICA';
    const tolvaMasa = usaCoextrusion ? 'B' : 'UNICA';

    if (tipoSalidaVisual.value === 'NATURAL') {
        let porcentajeRemovido = 0;
        const listaLimpia: any[] = [];

        recetaDinamica.value.forEach((item: any) => {
            const n = (item.nombreInsumo || item.nombreMateriaPrima || '').toUpperCase();
            const esColor = item.esColor || n.includes('MB') || n.includes('MASTER') || n.includes('COLOR');

            if (esColor) {
                porcentajeRemovido += parseFloat(item.cantidad || 0);
            } else {
                listaLimpia.push(item);
            }
        });

        if (listaLimpia.length > 0 && porcentajeRemovido > 0) {
            listaLimpia.sort((a: any, b: any) => (parseFloat(b.cantidad) || 0) - (parseFloat(a.cantidad) || 0));
            const materialPrincipal = listaLimpia.find((i: any) => i.esBase) || listaLimpia[0];

            if (materialPrincipal) {
                materialPrincipal.cantidad = (parseFloat(materialPrincipal.cantidad || 0) + porcentajeRemovido).toFixed(2);
            }
        }
        recetaDinamica.value = listaLimpia;
        form.value.masterbatchId = '';
        form.value.colorTexto = '';
    }

    const cargaPorc = Number(form.value.aditivoCarga || 0);

    recetaDinamica.value.forEach(item => {
        const destino = item.extrusoraDestino || 'UNICA';
        
        let factorCarga = 1;
        if (destino === tolvaMasa && cargaPorc > 0) factorCarga = (100 - cargaPorc) / 100;

        let factorCoex = 1;
        if (usaCoextrusion) {
            if (destino === 'A') factorCoex = form.value.porcentajeTolvaA / 100;
            if (destino === 'B') factorCoex = form.value.porcentajeTolvaB / 100;
            if (destino === 'C') factorCoex = form.value.porcentajeTolvaC / 100;
        }
        
        if (item.cantidad !== undefined) {
            item.cantidad = (Number(item.cantidad) * factorCarga * factorCoex).toFixed(2);
        }
    });

    const buscarInsumoDb = (keywords: string[]) => {
        return listaTodasMateriasPrimas.value.find(mp => keywords.some(kw => (mp.nombre || '').toUpperCase().includes(kw))) 
            || listaInventarioCompleto.value.find(mp => keywords.some(kw => (mp.nombre || '').toUpperCase().includes(kw)));
    };

    const est = buscarInsumoDb(['ESTEARATO']);
    if (est && !recetaDinamica.value.some(r => r.materiaPrimaId === est.id)) {
        recetaDinamica.value.push({
            id: 0, materiaPrimaId: est.id, nombreInsumo: est.nombre,
            cantidad: Number((kilosEstearato.value / (form.value.kilosTotales > 0 ? form.value.kilosTotales : 1) * 100).toFixed(2)), 
            densidad: est.pesoEspecifico || 1, esEstearato: true, extrusoraDestino: tolvaMasa
        });
    }

    if (form.value.conBrillo && form.value.porcBrillo > 0) {
        const keywordBrillo = form.value.tipoBrillo === '555' ? '555' : '777';
        let mpBrillo = buscarInsumoDb([`CRISTAL ${keywordBrillo}`, `BRILLO ${keywordBrillo}`, 'CRISTAL', 'BRILLO']);
        
        if (mpBrillo) {
            const factorCoex = tolvaCapa === 'A' ? (form.value.porcentajeTolvaA / 100) : 1;
            const cantidadGlobal = (Number(form.value.porcBrillo) * factorCoex).toFixed(2);
            recetaDinamica.value.push({
                id: 0, materiaPrimaId: mpBrillo.id, nombreInsumo: mpBrillo.nombre,
                cantidad: cantidadGlobal, densidad: mpBrillo.pesoEspecifico || 1, extrusoraDestino: tolvaCapa
            });
        }
    }

    if (form.value.aditivoUV && form.value.porcentajeUv > 0) {
        const mpUV = buscarInsumoDb(['UV']);
        if (mpUV) {
            const factorCoex = tolvaCapa === 'A' ? (form.value.porcentajeTolvaA / 100) : 1;
            const cantidadGlobal = (Number(form.value.porcentajeUv) * factorCoex).toFixed(2);
            recetaDinamica.value.push({
                id: 0, materiaPrimaId: mpUV.id, nombreInsumo: mpUV.nombre,
                cantidad: cantidadGlobal, densidad: mpUV.pesoEspecifico || 1, extrusoraDestino: tolvaCapa
            });
        }
    }

    if (form.value.aditivoCaucho && form.value.porcentajeCaucho > 0) {
        const mpCaucho = buscarInsumoDb(['CAUCHO']);
        if (mpCaucho) {
            const factorCoex = tolvaMasa === 'B' ? (form.value.porcentajeTolvaB / 100) : 1;
            const cantidadGlobal = (Number(form.value.porcentajeCaucho) * factorCoex).toFixed(2);
            recetaDinamica.value.push({
                id: 0, materiaPrimaId: mpCaucho.id, nombreInsumo: mpCaucho.nombre,
                cantidad: cantidadGlobal, densidad: mpCaucho.pesoEspecifico || 1, extrusoraDestino: tolvaMasa
            });
        }
    }

    if (cargaPorc > 0) {
        const mpCarga = buscarInsumoDb(['CARGA', 'CARBONATO', 'TIZA']);
        if (mpCarga) {
            const factorCoex = tolvaMasa === 'B' ? (form.value.porcentajeTolvaB / 100) : 1;
            const cantidadGlobal = (cargaPorc * factorCoex).toFixed(2);
            recetaDinamica.value.push({
                id: 0, materiaPrimaId: mpCarga.id, nombreInsumo: mpCarga.nombre,
                cantidad: cantidadGlobal, densidad: mpCarga.pesoEspecifico || 1, extrusoraDestino: tolvaMasa
            });
        }
    }

    ultimoPedidoGuardado.value = { clienteId: form.value.clienteId, numeroPedidoCliente: form.value.numeroPedidoCliente, notaPedido: form.value.notaPedido };

    await registrarProduccion();
    
    recetaDinamica.value = copiaProfundaOriginal;
    mutandoParaGuardar.value = false;

    if (!error.value) mostrarOpcionMismoPedido.value = true;
};

const continuarMismoPedido = () => {
    form.value.clienteId = ultimoPedidoGuardado.value.clienteId;
    form.value.numeroPedidoCliente = ultimoPedidoGuardado.value.numeroPedidoCliente;
    form.value.notaPedido = ultimoPedidoGuardado.value.notaPedido;
    
    mostrarOpcionMismoPedido.value = false;
    mensaje.value = "Datos del pedido recuperados. Seleccione el siguiente producto.";
};

defineExpose({ form, error, mensaje, registrarProduccion, recetaDinamica });
</script>

<template>
  <div class="contenedor-principal-produccion">
    
    <div class="bloque-superior">
        <div class="panel-izquierdo">
            <div class="hoja-contenedor" :style="{ opacity: imprimiendoHistorial ? '0.01' : '1', pointerEvents: imprimiendoHistorial ? 'none' : 'auto', transition: 'opacity 0.2s' }">
                <HojaImpresion 
                    id="hoja-de-impresion"
                    :form="form" 
                    :producto="productoSeleccionado" 
                    :cliente="clienteSeleccionado" 
                    :receta="recetaConExtrasParaVista" 
                    :colorFinal="colorFinalParaPDF" 
                    :densidad="densidadPT" 
                    :totalPorcentaje="100" 
                    :materiasPrimas="listaTodasMateriasPrimas" 
                    :ocultarFormula="ocultarFormula" 
                    :tipoSalidaVisual="tipoSalidaVisual"
                    @add-insumo="onAgregarInsumo" 
                    @remove-insumo="onQuitarInsumo" 
                    @update-receta="onActualizarReceta"  
                />
            </div>
        </div>

        <div class="panel-derecho">
            <div class="header-control">
                <h3>⚙️ Configuración</h3>
            </div>
            
            <div v-if="borradorDisponible" class="banner-borrador">
                <div class="banner-texto">
                    <span>📝 <strong>Tenés una orden sin terminar.</strong></span>
                    <small>Se guardó automáticamente la última vez.</small>
                </div>
                <div class="banner-acciones">
                    <button @click="recuperarBorrador" class="btn-borrador-ok">Recuperar</button>
                    <button @click="descartarBorrador" class="btn-borrador-no">Descartar</button>
                </div>
            </div>
            
            <label>Cliente</label>
            <select v-model="form.clienteId" style="margin-bottom:5px">
                <option disabled value="">Seleccione un cliente...</option>
                <option :value="1">ESTRUPLAST</option>
                <option v-for="c in clientes" :key="c.id" :value="c.id">
                    {{c.razonSocial}} {{ c.esFazon ? '' : '(Venta)' }}
                </option>
            </select>

            <label style="color:#f39c12;">📂 N° Pedido Cliente (OC):</label>
            <input type="text" v-model="form.numeroPedidoCliente" placeholder="Ej: OC-4455" style="font-weight:bold; border: 1px solid #f39c12; margin-bottom: 5px;" />

            <label style="color:#1abc9c;">🧾 Nota de Pedido (Flexxus):</label>
            <div class="fila-input" style="margin-bottom: 5px;">
                <input
                    type="text"
                    v-model="form.notaPedido"
                    placeholder="Ej: 12345"
                    style="font-weight:bold; border: 1px solid #1abc9c;"
                />
                <button
                    type="button"
                    class="btn-sugerido"
                    :disabled="!notaPedidoSugerida"
                    @click="aplicarNotaPedidoSugerida"
                    :title="notaPedidoSugerida ? `Copiar número anterior: ${notaPedidoSugerida}` : 'Sin sugerencia'"
                >
                    Usar: {{ notaPedidoSugerida || '-' }}
                </button>
            </div>
            
            <select v-model="form.productoTerminadoId">
                <option disabled value="">Seleccionar Producto...</option>
                <option v-for="p in productosDropdownOrdenados" :key="p.id" :value="p.id">
                    {{ p.esFazon ? '★ ' : '' }}{{ p.nombre }} {{ p.esGenerico ? '(A Medida)' : (p.esFazon ? '(Fazón)' : '(Estándar)') }}
                </option>
            </select>

            <div v-if="usaCoextrusionCalculado" class="fila-input" style="margin-top: 15px; border-top: 1px dashed #7f8c8d; padding-top: 10px; background: #e8f4f8; padding: 10px; border-radius: 6px; border: 1px solid #bde0fe; flex-wrap: wrap;">
                <div style="flex:1; min-width: 80px;" v-if="porcentajesPorTolva.A > 0 || form.porcentajeTolvaA > 0">
                    <label style="color:#2980b9; font-weight: bold; margin-top: 0;">🟦 Capa A (%)</label>
                    <input type="number" v-model="form.porcentajeTolvaA" min="1" max="99" @wheel.prevent style="font-weight:bold; color:#2980b9; border: 1px solid #3498db;" />
                </div>
                <div style="flex:1; min-width: 80px;" v-if="porcentajesPorTolva.B > 0 || form.porcentajeTolvaB > 0">
                    <label style="color:#27ae60; font-weight: bold; margin-top: 0;">🟩 Masa B (%)</label>
                    <input type="number" v-model="form.porcentajeTolvaB" disabled style="font-weight:bold; background:#eafaf1; color:#27ae60; border: 1px solid #2ecc71;" />
                </div>
                <div style="flex:1; min-width: 80px;" v-if="porcentajesPorTolva.C > 0 || form.porcentajeTolvaC > 0">
                    <label style="color:#d97706; font-weight: bold; margin-top: 0;">🟨 Capa C (%)</label>
                    <input type="number" v-model="form.porcentajeTolvaC" min="1" max="99" @wheel.prevent style="font-weight:bold; color:#d97706; border: 1px solid #f59e0b;" />
                </div>
                
                <div v-if="usaCoextrusionCalculado && (form.porcentajeTolvaA + form.porcentajeTolvaB + form.porcentajeTolvaC) !== 100" class="text-error" style="width: 100%; font-size: 11px; margin-top: 4px;">
                    ⚠️ Las tolvas suman {{ form.porcentajeTolvaA + form.porcentajeTolvaB + form.porcentajeTolvaC }}%. Deben sumar 100%.
                </div>
            </div>

            <div v-if="form.productoTerminadoId" class="caja-detalles-producto">
                
                <div v-if="productoSeleccionado && !productoSeleccionado.esFazon && !(productoSeleccionado.nombre || '').toUpperCase().includes('COLOR')" class="fila-input" style="margin-bottom: 15px; display: flex; gap: 10px;">
                    <button 
                        @click="tipoSalidaVisual = 'NORMAL'" 
                        type="button"
                        style="flex: 1; padding: 10px; border-radius: 6px; font-weight: 900; font-size: 14px; cursor: pointer; border: 2px solid #3498db; transition: all 0.2s;"
                        :style="tipoSalidaVisual === 'NORMAL' ? 'background: #3498db; color: white; box-shadow: 0 4px 10px rgba(52, 152, 219, 0.3);' : 'background: transparent; color: #3498db;'"
                    >
                        ESTÁNDAR
                    </button>
                    <button 
                        @click="tipoSalidaVisual = 'NATURAL'" 
                        type="button"
                        style="flex: 1; padding: 10px; border-radius: 6px; font-weight: 900; font-size: 14px; cursor: pointer; border: 2px solid #2ecc71; transition: all 0.2s;"
                        :style="tipoSalidaVisual === 'NATURAL' ? 'background: #2ecc71; color: white; box-shadow: 0 4px 10px rgba(46, 204, 113, 0.3);' : 'background: transparent; color: #2ecc71;'"
                    >NATURAL
                    </button>
                </div>

                <div v-if="listaLotesCliente.length > 0" class="box-fazon-selector">
                    <label style="color: #2ecc71;">♻️ Lote Recuperado (Fazón):</label>
                    <select v-model="loteFazonSeleccionadoId" @change="alCambiarLoteFazon" class="select-fazon">
                        <option disabled value="">Seleccionar Lote</option>
                        <option v-for="lote in listaLotesCliente" :key="lote.id" :value="lote.id">
                            {{ lote.nombre }} (Stock: {{ lote.stockActual }} kg)
                        </option>
                    </select>
                </div>

                <div style="margin-top: 15px; border-bottom: 1px dashed #7f8c8d; padding-bottom: 5px; margin-bottom: 10px;">
                    <label class="check-container" style="color: #f39c12; margin: 0 !important;">
                        <input type="checkbox" v-model="form.esProductoColor" /> 🎨 Lleva Masterbatch
                    </label>
                </div>

                <div v-if="mostrarCajaColor || form.esProductoColor || esProductoBlackout" class="box-color">
                    
                    <label style="color: #f39c12;">🎨 Seleccione Color / Masterbatch:</label>
                    <select v-model="form.masterbatchId">
                        <option disabled value="">Elegir Masterbatch...</option>
                        <option v-for="mb in todosLosMasterbatches" :key="mb.id" :value="mb.id">{{ mb.nombre }}</option>
                    </select>

                    <!-- SELECTOR EXCLUSIVO PARA BLACKOUT (Solo los botones) -->
                    <div v-if="esProductoBlackout" style="margin-top: 10px; padding: 10px; background: #ebf5fb; border: 1px dashed #3498db; border-radius: 6px;">
                        <label style="color: #2980b9; font-weight: bold; margin-bottom: 8px; margin-top: 0;">⚫ Nivel de Blackout (Master Blanco):</label>
                        <div style="display: flex; gap: 20px; align-items: center;">
                            <label class="check-container" style="color: #2c3e50; margin: 0 !important;">
                                <input type="radio" v-model="form.tipoBlackout" value="SIMPLE" /> Simple (5%)
                            </label>
                            <label class="check-container" style="color: #2c3e50; margin: 0 !important;">
                                <input type="radio" v-model="form.tipoBlackout" value="DOBLE" /> Doble (10%)
                            </label>
                        </div>
                    </div>
                </div>

                <div class="fila-input" style="margin-top: 5px;">
                    <div style="flex:1">
                        <label style="color:#3498db;">✏️ Texto Color (Opcional):</label>
                        <input type="text" v-model="form.colorTexto" placeholder="Ej: AZUL PANTONE..." style="font-weight:bold; color:#2980b9;" />
                    </div>
                </div>

                <div style="display: flex; justify-content: space-between; align-items: flex-end; margin-top: 15px; border-bottom: 1px dashed #7f8c8d; padding-bottom: 3px; margin-bottom: 5px;">
                    <label class="lbl-sep" style="border: none; margin: 0 !important; padding: 0;">
                        Medidas: <span v-if="medidasBloqueadas" style="color:#e74c3c">(FIJAS)</span><span v-else style="color:#2ecc71">(EDITABLES)</span>
                    </label>
                    <label class="check-container" style="margin: 0 !important; color: #3498db;">
                        <input type="checkbox" v-model="form.esBobina" /> 🗞️ Formato Bobina
                    </label>
                </div>
                
                <div style="font-size:11px; color:#bbb; margin-top:-5px; margin-bottom:5px;">
                    <span v-if="limiteMaximo > 0">Rango: {{ limiteMinimo }} - {{ limiteMaximo }} mm</span>
                    <span v-else-if="limiteMinimo > 0">Mínimo: {{ limiteMinimo }} mm (Sin tope)</span>
                </div>

                <div class="fila-input">
                    <div v-if="!form.esBobina">
                        <label>Largo (mm)</label>
                        <input type="number" v-model="form.largo" :disabled="medidasBloqueadas" :class="{'input-lock': medidasBloqueadas}" @wheel.prevent />
                    </div>
                    
                    <div v-else>
                        <label style="color:#f39c12; margin-bottom: 2px;">Kilos x Bobina</label>
                        <input type="number" v-model="form.kilosPorBobina" step="0.1" style="border: 2px solid #f39c12; font-weight: bold; background: #fff3e0; color: #d35400; margin-bottom: 2px;" @wheel.prevent />
                        <small style="color: #7f8c8d; font-size: 10px; font-weight: bold; display: block;">Largo calculado: {{ form.largo }} mm</small>
                    </div>
                    
                    <div>
                        <label>Ancho (mm)</label>
                        <input type="number" v-model="form.ancho" :disabled="medidasBloqueadas" :class="{'input-lock': medidasBloqueadas}" @wheel.prevent />
                    </div>
                </div>
                
                <div class="fila-input">
                    <div :class="{ 'error-espesor': !espesorValido }">
                        <label>Espesor (mm)</label>
                        <input type="number" v-model="form.espesor" step="0.01" 
                            :disabled="medidasBloqueadas" 
                            :class="{'input-lock': medidasBloqueadas, 'input-error': !espesorValido}" 
                            style="font-weight:bold;" @wheel.prevent />
                        
                        <span v-if="!espesorValido" style="color: #e74c3c; font-size: 11px; font-weight: bold; display: block; margin-top: 4px;">
                            <span v-if="limiteMaximo > 0">⚠️ Rango permitido: {{ limiteMinimo }} a {{ limiteMaximo }} mm</span>
                            <span v-else>⚠️ Espesor mínimo permitido: {{ limiteMinimo }} mm</span>
                        </span>
                    </div>
                    <div>
                        <label>Cantidad</label>
                        <input type="number" v-model="form.cantidad" min="1" @wheel.prevent />
                    </div>
                </div>
                
                <div class="fila-input" style="margin-top:10px; border-top:1px dashed #7f8c8d; padding-top:10px; display: flex; gap: 10px;">
                    <div style="flex:1">
                        <label style="color:#e67e22;">🔥 Desperdicio Fijo</label>
                        <div style="padding: 8px; background: #fdf2e9; border: 1px solid #e67e22; border-radius: 4px; color:#e67e22; font-weight:bold; text-align: center;">
                            8 %
                        </div>
                    </div>
                    <div style="flex:1">
                        <label style="color:#2980b9;">Estearato</label>
                        <div style="padding: 8px; background: #ebf5fb; border: 1px solid #3498db; border-radius: 4px; color:#2980b9; font-weight:bold; text-align: center;">
                            {{ Number(kilosEstearato).toFixed(3) }} Kg
                        </div>
                    </div>
                </div>

                <div class="resumen-peso">
                    Peso Final: {{ form.kilosTotales }} Kg <small style="color:#bbb; display:block;">(Consumo Real MP +8%)</small>
                    
                    <div v-if="cantidadPalletsUsuario > 1" style="color:#3498db; margin-top: 8px; font-weight: bold; background: #ebf5fb; padding: 5px; border-radius: 4px; font-size: 12px; border-left: 3px solid #3498db; text-align: left;">
                        📦 Se dividirá en {{ cantidadPalletsUsuario }} pallets internos <br>
                        <span style="color:#7f8c8d; font-size: 10px;">(Límite de este cliente: {{ clienteSeleccionado?.limiteKilosPallet || clienteSeleccionado?.LimiteKilosPallet || 1000 }} kg)</span>
                    </div>
                </div>
                
                <label class="lbl-sep">Aditivos:</label>
                
                <div class="fila-control-aditivo" style="align-items: flex-start;">
                    <label class="check-container" :class="{ 'disabled': form.espesor < 1 }" style="margin-top: 5px !important;">
                        <input type="checkbox" v-model="form.conBrillo" :disabled="form.espesor < 1" /> ✨ Brillo
                    </label>
                    <div v-if="form.conBrillo" class="bloque-derecha-brillo">
                        <select v-model="form.tipoBrillo" class="select-brillo">
                            <option value="777">Brillo 777</option>
                            <option value="555">Brillo 555 (Cristal)</option>
                        </select>
                        <div class="input-porcentaje">
                            <input type="number" v-model="form.porcBrillo" step="0.01" min="0" @wheel.prevent /> %
                        </div>
                    </div>
                </div>

                <div class="fila-control-aditivo">
                    <label class="check-container" :class="{ 'disabled': !form.conBrillo }">
                        <input type="checkbox" v-model="form.llevaFilm" :disabled="!form.conBrillo" /> 🛡️ Con Film
                    </label>
                </div>
                
                <div class="fila-control-aditivo">
                    <label class="check-container">
                        <input type="checkbox" v-model="form.esGofrado" /> 🧇 Gofrado
                    </label>
                </div>

                <div class="fila-control-aditivo">
                    <label class="check-container">
                        <input type="checkbox" v-model="form.aditivoUV" /> ☀️ UV
                    </label>
                    <div v-if="form.aditivoUV" class="bloque-derecha">
                        <div class="input-porcentaje">
                            <input type="number" v-model="form.porcentajeUv" step="0.01" min="0" @wheel.prevent /> %
                        </div>
                    </div>
                </div>
                
                <div class="fila-control-aditivo">
                    <label class="check-container">
                        <input type="checkbox" v-model="form.aditivoCaucho" /> 🚜 Caucho
                    </label>
                    <div v-if="form.aditivoCaucho" class="bloque-derecha">
                        <div class="input-porcentaje">
                            <input type="number" v-model="form.porcentajeCaucho" step="0.01" min="0" @wheel.prevent /> %
                        </div>
                    </div>
                </div>

                <div style="margin-top: 5px; margin-bottom: 15px;">
                    <div class="fila-control-aditivo">
                        <label class="check-container">
                            <input type="checkbox" v-model="uiLlevaImpresion" /> 🖨️ Impresión
                        </label>
                    </div>
                    
                    <div v-if="uiLlevaImpresion" style="margin-top: 4px; margin-left: 28px; padding: 10px 15px; background: #eff6ff; border-radius: 8px; border: 1px solid #bfdbfe; border-left: 4px solid #3b82f6; display: flex; justify-content: space-between; align-items: center; box-shadow: 0 2px 4px rgba(59, 130, 246, 0.05);">
                        <div style="display: flex; flex-direction: column; gap: 2px;">
                            <span style="color: #1e40af; font-weight: 800; font-size: 0.85rem;">🪨 Carga Mineral</span>
                            <span style="color: #60a5fa; font-size: 0.75rem; font-weight: 600;">Proporción para impresión</span>
                        </div>
                        
                        <div style="display: flex; align-items: center; background: white; border: 1px solid #93c5fd; border-radius: 6px; padding: 2px 10px;">
                            <input 
                                type="number" 
                                v-model="form.aditivoCarga" 
                                @wheel.prevent 
                                placeholder="0"
                                style="width: 45px; border: none; outline: none; font-weight: 900; color: #1e293b; text-align: right; background: transparent; padding: 4px; font-size: 1rem;"
                            />
                            <span style="color: #3b82f6; font-weight: 900; margin-left: 5px; font-size: 0.9rem;">%</span>
                        </div>
                    </div>
                </div>

                <label style="margin-top:10px; font-size:13px; color:#bdc3c7">⚡ Tratamiento Corona:</label>
                <select v-model="form.tipoCorona">
                    <option value="Ninguno">Sin Tratamiento</option>
                    <option value="Simple">Simple</option>
                    <option value="Doble">Doble</option>
                </select>
                
                <template v-if="!uiLlevaImpresion">
                    <label class="lbl-sep">Cargas:</label>
                    <div class="fila-input">
                        <div style="flex:1">
                            <label>Carga Mineral (%)</label>
                            <input type="number" v-model="form.aditivoCarga" @wheel.prevent />
                        </div>
                    </div>
                </template>

            </div>
            
            <div class="fila-input" style="margin-top:10px">
                <div style="width: 100%">
                    <label>Obs:</label>
                    <input type="text" v-model="form.observacion" style="width:100%" />
                </div>
            </div>
            
            <div v-if="errorBasePorcentaje && recetaDinamica.length > 0" class="alerta-error">
                ⚠️ {{ errorBasePorcentaje }}
            </div>
            
            <div v-if="hayBloqueoDeStock" class="alerta-stock-warning">
                <h4>⚠️ Material Insuficiente (Stock Libre Negativo)</h4>
                <p style="margin: 0 0 5px 0; font-size: 11px;">La orden nacerá como <strong>Pendiente</strong>, pero requerirá compras para producirse:</p>
                <ul>
                    <li v-for="(falla, i) in insumosSinStock" :key="i">
                        <strong>{{ falla.nombre }}</strong>: Faltan {{ falla.diferencia.toFixed(2) }} kg (Disp: {{ falla.disponible }})
                    </li>
                </ul>
            </div>

            <button 
                class="btn-guardar" 
                @click="procesarGuardado" 
                :disabled="guardando || loading || form.clienteId === '' || !form.productoTerminadoId || !espesorValido || !!errorBasePorcentaje || (usaCoextrusionCalculado && (form.porcentajeTolvaA + form.porcentajeTolvaB + form.porcentajeTolvaC) !== 100)" 
                :class="{ 'btn-warning': hayBloqueoDeStock && form.clienteId !== '' && form.productoTerminadoId && espesorValido }"
            >
                <span v-if="guardando">⏳ GUARDANDO ORDEN...</span>
                <span v-else-if="loading">⏳ PROCESANDO...</span>
                <span v-else-if="form.clienteId === '' || !form.productoTerminadoId">🚫 SELECCIONE CLIENTE Y PRODUCTO</span>
                <span v-else-if="!espesorValido">🚫 ERROR: ESPESOR FUERA DE RANGO</span>
                <span v-else-if="!!errorBasePorcentaje">🚫 ERROR EN PORCENTAJES DE MEZCLA</span>
                <span v-else-if="usaCoextrusionCalculado && (form.porcentajeTolvaA + form.porcentajeTolvaB + form.porcentajeTolvaC) !== 100">🚫 LAS TOLVAS DEBEN SUMAR 100%</span>
                <span v-else-if="hayBloqueoDeStock">💾 GUARDAR PENDIENTE (FALTA STOCK)</span>
                <span v-else>💾 GUARDAR ORDEN LISTA</span>
            </button>
            
            <div v-if="mostrarOpcionMismoPedido" class="banner-borrador" style="border-left-color: #2ecc71; margin-top: 15px;">
                <div class="banner-texto">
                    <span style="color: #2ecc71;">✅ <strong>Orden Guardada</strong></span>
                    <small style="color: #ecf0f1;">¿Deseas seguir cargando ítems en este pedido?</small>
                </div>
                <div class="banner-acciones" style="margin-top: 8px;">
                    <button @click="continuarMismoPedido" class="btn-borrador-ok" style="background-color: #3498db; width: 100%;">Sí, mantener cliente y OC</button>
                    <button @click="mostrarOpcionMismoPedido = false" class="btn-borrador-no" style="color: #ecf0f1; width: 100%;">Terminar</button>
                </div>
            </div>

            <p v-else-if="mensaje" class="success">{{ mensaje }}</p>
            <p v-if="error" class="error">{{ error }}</p>
        </div>
    </div>

    <div class="bloque-inferior">
        <ListaProduccion 
            ref="listaProduccionRef" 
            @imprimir-historial="imprimirDesdeHistorial" 
            @imprimir-carga-consolidada="imprimirDesdeHistorial" 
            @imprimir-lote-op="imprimirLoteOPsDesdeHistorial"
        />
    </div>

  </div>
  <div style="position: absolute; left: -9999px; top: -9999px; opacity: 0; pointer-events: none;">
    <div id="impresion-fantasma">
        <HojaImpresion 
            :form="form" 
            :producto="productoSeleccionado" 
            :cliente="clienteSeleccionado" 
            :receta="recetaConExtrasParaVista" 
            :colorFinal="colorFinalParaPDF" 
            :densidad="densidadPT" 
            :totalPorcentaje="100" 
            :materiasPrimas="listaTodasMateriasPrimas" 
            :ocultarFormula="ocultarFormula" 
            :tipoSalidaVisual="tipoSalidaVisual"
        />
    </div>
  </div>
</template>

<style scoped>
.contenedor-principal-produccion { display: flex; flex-direction: column; width: 100%; min-height: 100vh; font-family: 'Segoe UI', sans-serif; background-color: #ecf0f1; }
.bloque-superior { display: flex; width: 100%; flex-wrap: wrap; }
.panel-izquierdo { flex: 1; background-color: #e0e6ed; display: flex; justify-content: center; align-items: flex-start; padding: 20px; border-right: 1px solid #bdc3c7; overflow: hidden; min-width: 400px; }
.hoja-contenedor { background: white; width: 210mm; min-height: 297mm; box-shadow: 0 10px 25px rgba(0,0,0,0.1); transform: scale(0.80); transform-origin: top center; margin-bottom: -350px; }
.panel-derecho { width: 350px; min-width: 350px; background-color: #2c3e50; color: white; display: flex; flex-direction: column; padding: 20px; box-shadow: -5px 0 15px rgba(0,0,0,0.1); z-index: 10; border-left: 1px solid #34495e; }
.bloque-inferior { width: 100%; padding: 7px; background-color: #f8f9fa; border-top: 3px solid #bdc3c7; }
.header-control h3 { margin-top: 0; border-bottom: 2px solid #3498db; padding-bottom: 10px; color: #ecf0f1; font-size: 1.1rem; }
label { display: block; margin-top: 8px; font-size: 13px; color: #bdc3c7; font-weight: 600; }
select, input { width: 100%; padding: 8px; margin-top: 2px; border-radius: 4px; border: none; font-size: 13px; box-sizing: border-box; background: #ecf0f1; color: #2c3e50; }
input[type=number]::-webkit-inner-spin-button, input[type=number]::-webkit-outer-spin-button { -webkit-appearance: none; margin: 0; }
input[type=number] { -moz-appearance: textfield; appearance: textfield; }
.fila-input { display: flex; gap: 8px; margin-bottom: 5px; }
.btn-sugerido { width: 130px; margin-top: 2px; border-radius: 4px; border: 1px solid #1abc9c; background: transparent; color: #1abc9c; font-weight: bold; cursor: pointer; font-size: 12px; padding: 8px; }
.btn-sugerido:disabled { opacity: 0.5; cursor: not-allowed; }
.seccion-medidas-editables { background: #34495e; padding: 12px; border-radius: 6px; margin-top: 15px; border: 1px solid #4e6475; }
.box-color { margin-bottom: 15px; border: 1px dashed #f39c12; padding: 5px; border-radius: 4px; }
.lbl-sep { color: #f1c40f !important; font-weight: bold; border-bottom: 1px dashed #7f8c8d; padding-bottom: 3px; margin-top: 15px !important; margin-bottom: 5px; }
.resumen-peso { font-weight: bold; color: #2ecc71; text-align: right; margin-top: 10px; font-size: 14px; border-top: 1px solid #7f8c8d; padding-top: 5px; }
.check-container { display: flex; align-items: center; cursor: pointer; color: #ecf0f1; font-weight: bold; font-size: 13px; margin-top: 8px !important; }
.check-container input { width: auto; margin-right: 8px; }
.check-container.disabled { opacity: 0.5; cursor: not-allowed; }
.alerta-error { background: #c0392b; color: white; padding: 10px; border-radius: 5px; margin-top: 15px; font-weight: bold; text-align: center; font-size: 12px; }
.alerta-stock-warning { background-color: #fff9e6; border: 1px solid #f1c40f; color: #d35400; padding: 10px; border-radius: 6px; margin-top: 15px; font-size: 12px; text-align: left; }
.alerta-stock-warning h4 { margin: 0 0 5px 0; color: #e67e22; font-size: 13px; }
.alerta-stock-warning ul { margin: 0; padding-left: 20px; }
.btn-guardar { background: #27ae60; color: white; margin-top: 20px; border: none; padding: 12px; border-radius: 6px; cursor: pointer; font-size: 1em; font-weight: bold; width: 100%; transition: background 0.3s; }
.btn-guardar:hover { background: #2ecc71; }
.btn-guardar:disabled { background: #7f8c8d; cursor: not-allowed; opacity: 0.7; }
.btn-warning { background: #f39c12 !important; color: white !important; }
.btn-warning:hover { background: #e67e22 !important; }
.success { color: #2ecc71; text-align: center; font-weight: bold; margin-top: 10px; font-size: 13px; }
.error { color: #e74c3c; text-align: center; font-weight: bold; margin-top: 10px; font-size: 13px; }
.fila-control-aditivo { display: flex; justify-content: space-between; align-items: center; margin-top: 8px; }
.input-porcentaje { display: flex; align-items: center; background: #ecf0f1; border-radius: 4px; padding-right: 5px; color: #333; }
.input-porcentaje input { width: 45px !important; margin: 0 !important; text-align: right; background: transparent; color: #333; }
.bloque-derecha-brillo { display: flex; flex-direction: column; align-items: flex-end; gap: 4px; }
.select-brillo { width: 130px; padding: 4px; font-size: 11px; margin: 0; background: #ecf0f1; border-radius: 4px; border: none; color: #2c3e50; font-weight: bold; }
.bloque-derecha { display: flex; flex-direction: column; align-items: flex-end; }
.input-lock { background-color: #4a5d6e !important; color: #bdc3c7 !important; cursor: not-allowed; border: 1px solid #3e4f5e !important; }
.input-error { border: 2px solid #e74c3c !important; background-color: #fab1a0 !important; color: #c0392b !important; }
.grupo-botones-pdf { display: flex; gap: 5px; margin-top: 10px; }
.btn-imprimir { flex: 1; padding: 8px; border: none; border-radius: 6px; cursor: pointer; font-weight: bold; font-size: 12px; color: white; }
.btn-orden { background: #34495e; border: 1px solid #7f8c8d; } .btn-orden:hover { background: #2980b9; }
.btn-carga { background: #8e44ad; border: 1px solid #9b59b6; } .btn-carga:hover { background: #9b59b6; }
.box-fazon-selector { background-color: #27ae60; padding: 10px; border-radius: 6px; margin-top: 10px; border: 1px solid #2ecc71; }
.box-fazon-selector label { color: white !important; }
.select-fazon { background-color: white; font-weight: bold; color: #2c3e50; border: 2px solid #2ecc71; }
.caja-detalles-producto { background-color: #34495e; padding: 15px; border-radius: 8px; margin-top: 15px; border: 1px solid #4a6278; box-shadow: inset 0 2px 4px rgba(0,0,0,0.1); }
.alerta-pallets { background-color: #fff3cd; padding: 15px; border-radius: 8px; margin-top: 15px; color: #856404; border: 1px solid #ffeeba; }
.banner-borrador { background-color: #34495e; border-left: 4px solid #f1c40f; padding: 12px; border-radius: 6px; margin-bottom: 15px; display: flex; flex-direction: column; gap: 10px; box-shadow: 0 4px 6px rgba(0,0,0,0.1); }
.banner-texto span { color: #f1c40f; font-size: 13px; display: block; }
.banner-texto small { color: #bdc3c7; font-size: 11px; }
.banner-acciones { display: flex; gap: 8px; }
.btn-borrador-ok { flex: 1; background: #27ae60; color: white; border: none; padding: 6px; border-radius: 4px; font-weight: bold; cursor: pointer; font-size: 11px; }
.btn-borrador-ok:hover { background: #2ecc71; }
.btn-borrador-no { flex: 1; background: transparent; color: #bdc3c7; border: 1px solid #7f8c8d; padding: 6px; border-radius: 4px; font-weight: bold; cursor: pointer; font-size: 11px; }
.btn-borrador-no:hover { background: #95a5a6; color: white; }
@media (max-width: 1000px) { 
    .bloque-superior { flex-direction: column; } 
    .panel-izquierdo { width: 100%; border-right: none; border-bottom: 1px solid #bdc3c7; } 
    .panel-derecho { width: 100%; min-width: auto; } 
    .hoja-contenedor { transform: scale(0.55); margin-bottom: -400px; } 
}
</style>