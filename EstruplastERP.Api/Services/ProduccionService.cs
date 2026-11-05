using EstruplastERP.Api.Dtos;
using EstruplastERP.Core;
using EstruplastERP.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace EstruplastERP.Api.Services
{
    public class ProduccionService
    {
        private readonly ApplicationDbContext _context;

        public ProduccionService(ApplicationDbContext context)
        {
            _context = context;
        }

        private decimal AplicarToleranciaStock(decimal cantidadPedida, decimal stockActual)
        {
            if (cantidadPedida < 100m) return cantidadPedida;

            decimal diferencia = Math.Abs(cantidadPedida - stockActual);

            if (diferencia <= 0.3m)
            {
                return stockActual;
            }

            return cantidadPedida;
        }

        private async Task<List<DetalleConsumoDto>> AplicarSustitucionFazon(int clienteId, List<DetalleConsumoDto> consumosOriginales)
        {
            var reglas = await _context.ClientesMaterialesFazon
                .Where(c => c.ClienteId == clienteId)
                .ToListAsync();

            if (!reglas.Any()) return consumosOriginales;

            var consumosFinales = new List<DetalleConsumoDto>();

            foreach (var item in consumosOriginales)
            {
                var regla = reglas.FirstOrDefault(r => r.MaterialGenericoId == item.MateriaPrimaId);
                consumosFinales.Add(new DetalleConsumoDto
                {
                    MateriaPrimaId = regla != null ? regla.MaterialRealId : item.MateriaPrimaId,
                    CantidadKilos = item.CantidadKilos
                });
            }
            return consumosFinales;
        }

        // =========================================================================
        // 🚀 NUEVO MOTOR MATEMÁTICO CENTRALIZADO EN BACKEND
        // =========================================================================
        public async Task<SimulacionResponseDto> CalcularSimulacionOrden(SimulacionRequestDto dto)
        {
            var response = new SimulacionResponseDto();

            var producto = await _context.Productos
                .Include(p => p.Formulas)
                    .ThenInclude(f => f.MateriaPrima)
                        .ThenInclude(mp => mp.Cliente)
                .FirstOrDefaultAsync(p => p.Id == dto.ProductoId);

            if (producto == null)
                throw new Exception("Producto terminado no encontrado.");

            var todasMateriasPrimas = await _context.Productos
                .Include(p => p.Cliente)
                .Where(p => p.EsMateriaPrima || p.EsScrap || p.CategoriaInsumoId > 0)
                .ToListAsync();

            // 1. CÁLCULO GEOMÉTRICO Y DE PESOS (BOBINA VS LÁMINA)
            decimal densidad = producto.PesoEspecifico > 0 ? producto.PesoEspecifico : 1.1m;
            int cantidad = dto.Cantidad > 0 ? dto.Cantidad : 1;

            bool esBobina = dto.EsBobina ||
                            producto.Nombre.ToUpper().Contains("BOBINA") ||
                            producto.Nombre.ToUpper().Contains("ROLLO") ||
                            dto.Largo > 5000;

            if (esBobina)
            {
                decimal kBob = dto.KilosPorBobina;
                if (kBob <= 0 && dto.Largo > 5000 && dto.Ancho > 0 && dto.Espesor > 0)
                {
                    kBob = Math.Round((dto.Largo * dto.Ancho * dto.Espesor * densidad) / 1000000m, 2);
                }

                response.KilosPorBobinaCalculado = kBob;
                response.KilosNetos = Math.Round(kBob * cantidad, 2);

                if (dto.Ancho > 0 && dto.Espesor > 0 && densidad > 0 && kBob > 0)
                {
                    response.LargoCalculado = Math.Round((kBob * 1000000m) / (dto.Ancho * dto.Espesor * densidad), 0);
                }
            }
            else
            {
                response.LargoCalculado = dto.Largo;
                if (dto.Largo > 0 && dto.Ancho > 0 && dto.Espesor > 0)
                {
                    decimal pesoUnaPieza = (dto.Largo * dto.Ancho * dto.Espesor * densidad) / 1000000m;
                    response.KilosNetos = Math.Round(pesoUnaPieza * cantidad, 2);
                }
            }

            decimal factorMerma = 1m + (dto.MermaPorcentaje / 100m);
            response.KilosBrutos = Math.Round(response.KilosNetos * factorMerma, 2);

            // 2. SUGERENCIA DE PALLETS SEGÚN CLIENTE
            decimal limitePallet = 1000m;
            if (dto.ClienteId.HasValue && dto.ClienteId.Value > 0)
            {
                var cliente = await _context.Clientes.FindAsync(dto.ClienteId.Value);
                if (cliente != null && cliente.LimiteKilosPallet > 0)
                    limitePallet = cliente.LimiteKilosPallet;
            }
            response.PalletsSugeridos = response.KilosNetos > limitePallet
                ? (int)Math.Ceiling(response.KilosNetos / limitePallet)
                : 1;

            // 3. ARMADO DE LA MATRIZ BASE Y DETECCIÓN DE TOLVAS
            var itemsMatriz = new List<ItemTrabajoInterno>();

            if (dto.ItemsModificados != null && dto.ItemsModificados.Any())
            {
                foreach (var mod in dto.ItemsModificados)
                {
                    var mp = todasMateriasPrimas.FirstOrDefault(m => m.Id == mod.MateriaPrimaId);
                    if (mp == null) continue;
                    itemsMatriz.Add(new ItemTrabajoInterno
                    {
                        MateriaPrima = mp,
                        PorcentajeOriginal = mod.Porcentaje,
                        ExtrusoraDestino = string.IsNullOrWhiteSpace(mod.ExtrusoraDestino) ? "UNICA" : mod.ExtrusoraDestino.ToUpper(),
                        EsOriginal = mod.EsOriginal
                    });
                }
            }
            else if (producto.Formulas != null)
            {
                foreach (var f in producto.Formulas)
                {
                    var mp = f.MateriaPrima ?? todasMateriasPrimas.FirstOrDefault(m => m.Id == f.MateriaPrimaId);
                    if (mp == null) continue;

                    string n = (mp.Nombre ?? "").ToUpper();
                    // Separamos aditivos fijos que se controlan por parámetros para evitar "fantasmas"
                    if (n.Contains("CARGA") || n.Contains("CARBONATO") || n.Contains("TIZA"))
                    {
                        if (dto.AditivoCargaPorcentaje == 0) dto.AditivoCargaPorcentaje = f.Cantidad;
                        continue;
                    }
                    if (n.Contains("ESTEARATO"))
                    {
                        dto.ConEstearato = true;
                        continue;
                    }

                    itemsMatriz.Add(new ItemTrabajoInterno
                    {
                        MateriaPrima = mp,
                        PorcentajeOriginal = f.Cantidad,
                        ExtrusoraDestino = string.IsNullOrWhiteSpace(f.ExtrusoraDestino) ? "UNICA" : f.ExtrusoraDestino.ToUpper(),
                        EsOriginal = true
                    });
                }
            }

            bool usaCoextrusion = itemsMatriz.Any(i => i.ExtrusoraDestino == "A" || i.ExtrusoraDestino == "B" || i.ExtrusoraDestino == "C");
            string tolvaCapa = usaCoextrusion ? "A" : "UNICA";
            string tolvaMasa = usaCoextrusion ? "B" : "UNICA";

            // 4. GESTIÓN INTELIGENTE DE COLOR Y MODO "NATURAL"
            bool esModoNatural = string.Equals(dto.ModoSalida, "NATURAL", StringComparison.OrdinalIgnoreCase);

            if (esModoNatural)
            {
                // En modo NATURAL quitamos cualquier Masterbatch antes de balancear para que el Virgen absorba su %
                itemsMatriz.RemoveAll(i => EsColor(i.MateriaPrima));
            }
            else if (dto.MasterbatchId.HasValue && dto.MasterbatchId.Value > 0)
            {
                var mpColorElegido = todasMateriasPrimas.FirstOrDefault(m => m.Id == dto.MasterbatchId.Value);
                if (mpColorElegido != null)
                {
                    var colorExistente = itemsMatriz.FirstOrDefault(i => EsColor(i.MateriaPrima));
                    if (colorExistente != null)
                    {
                        colorExistente.MateriaPrima = mpColorElegido;
                        if (colorExistente.PorcentajeOriginal <= 0) colorExistente.PorcentajeOriginal = 2m;
                    }
                    else
                    {
                        var itemVirgen = itemsMatriz.FirstOrDefault(i => EsVirgen(i.MateriaPrima));
                        string destinoIdeal = itemVirgen != null ? itemVirgen.ExtrusoraDestino : "UNICA";
                        itemsMatriz.Add(new ItemTrabajoInterno
                        {
                            MateriaPrima = mpColorElegido,
                            PorcentajeOriginal = 2m,
                            ExtrusoraDestino = destinoIdeal,
                            EsOriginal = false
                        });
                    }
                }
            }

            // 5. SUSTITUCIÓN FAZÓN (SI APLICA)
            if (dto.LoteFazonId.HasValue && dto.LoteFazonId.Value > 0)
            {
                var loteFazon = todasMateriasPrimas.FirstOrDefault(m => m.Id == dto.LoteFazonId.Value);
                if (loteFazon != null)
                {
                    var itemASustituir = itemsMatriz.FirstOrDefault(i => EsMolido(i.MateriaPrima) || (i.MateriaPrima.Id >= 990 && i.MateriaPrima.Id <= 999));
                    if (itemASustituir != null) itemASustituir.MateriaPrima = loteFazon;
                }
            }
            else if (dto.ClienteId.HasValue && dto.ClienteId.Value > 0)
            {
                var reglasFazon = await _context.ClientesMaterialesFazon
                    .Where(c => c.ClienteId == dto.ClienteId.Value)
                    .ToListAsync();

                foreach (var item in itemsMatriz)
                {
                    var regla = reglasFazon.FirstOrDefault(r => r.MaterialGenericoId == item.MateriaPrima.Id);
                    if (regla != null)
                    {
                        var mpReal = todasMateriasPrimas.FirstOrDefault(m => m.Id == regla.MaterialRealId);
                        if (mpReal != null) item.MateriaPrima = mpReal;
                    }
                }
            }

            // 6. BALANCEO DE MATRIZ POR TOLVA (100% BASE + MOLIDO + COLOR) Y COMPRESIÓN POR CARGA
            var tolvasNombres = new[] { "UNICA", "A", "B", "C" };
            foreach (var tolva in tolvasNombres)
            {
                var itemsTolva = itemsMatriz.Where(i => i.ExtrusoraDestino == tolva).ToList();
                if (!itemsTolva.Any()) continue;

                var molidos = itemsTolva.Where(i => EsMolido(i.MateriaPrima)).ToList();
                var noMolidos = itemsTolva.Where(i => !EsMolido(i.MateriaPrima)).ToList();

                decimal sumaMolidos = Math.Min(molidos.Sum(m => m.PorcentajeOriginal), 100m);
                molidos.ForEach(m => m.PorcentajeCalculado = m.PorcentajeOriginal);

                decimal espacioLibreMatriz = 100m - sumaMolidos;

                var basesVirgen = noMolidos.Where(i => EsVirgen(i.MateriaPrima)).ToList();
                var dependientes = noMolidos.Where(i => !EsVirgen(i.MateriaPrima)).ToList();

                decimal sumaDependientes = dependientes.Sum(d => d.PorcentajeOriginal);

                if (basesVirgen.Any())
                {
                    decimal restoParaBase = Math.Max(0m, 100m - sumaDependientes);
                    decimal sumaBasesOrig = basesVirgen.Sum(b => b.PorcentajeOriginal);

                    foreach (var b in basesVirgen)
                    {
                        decimal pesoRelativo = sumaBasesOrig > 0 ? (b.PorcentajeOriginal / sumaBasesOrig) : (1m / basesVirgen.Count);
                        b.PorcentajeOriginal = restoParaBase * pesoRelativo;
                    }
                }

                // Factor de compresión si hay Carga Mineral en la tolva de Masa
                decimal factorCompresionCarga = (tolva == tolvaMasa && dto.AditivoCargaPorcentaje > 0)
                    ? (100m - dto.AditivoCargaPorcentaje) / 100m
                    : 1m;

                foreach (var item in noMolidos)
                {
                    decimal valorEnTolva = (item.PorcentajeOriginal / 100m) * espacioLibreMatriz;
                    item.PorcentajeCalculado = Math.Round(valorEnTolva * factorCompresionCarga, 2);
                }

                if (tolva == tolvaMasa && dto.AditivoCargaPorcentaje > 0)
                {
                    foreach (var m in molidos)
                    {
                        m.PorcentajeCalculado = Math.Round(m.PorcentajeCalculado * factorCompresionCarga, 2);
                    }
                }
            }

            // 7. CÁLCULO DE KILOS POR TOLVA E INYECCIÓN DE ADITIVOS / CARGAS
            decimal porcA = usaCoextrusion ? dto.PorcentajeTolvaA : 100m;
            decimal porcB = usaCoextrusion ? dto.PorcentajeTolvaB : 100m;
            decimal porcC = usaCoextrusion ? dto.PorcentajeTolvaC : 100m;

            decimal kilosTolvaA = response.KilosBrutos * (porcA / 100m);
            decimal kilosTolvaB = response.KilosBrutos * (porcB / 100m);
            decimal kilosTolvaC = response.KilosBrutos * (porcC / 100m);

            foreach (var item in itemsMatriz)
            {
                decimal kilosBaseTolva = response.KilosBrutos;
                if (item.ExtrusoraDestino == "A") kilosBaseTolva = kilosTolvaA;
                else if (item.ExtrusoraDestino == "B") kilosBaseTolva = kilosTolvaB;
                else if (item.ExtrusoraDestino == "C") kilosBaseTolva = kilosTolvaC;

                item.KilosTeoricos = Math.Round((kilosBaseTolva * item.PorcentajeCalculado) / 100m, 2);
            }

            // Inyección de Carga Mineral visible
            if (dto.AditivoCargaPorcentaje > 0)
            {
                var mpCarga = BuscarInsumoPorPalabras(todasMateriasPrimas, "CARGA", "CARBONATO", "TIZA");
                if (mpCarga != null)
                {
                    decimal baseMasa = tolvaMasa == "B" ? kilosTolvaB : response.KilosBrutos;
                    itemsMatriz.Add(new ItemTrabajoInterno
                    {
                        MateriaPrima = mpCarga,
                        ExtrusoraDestino = tolvaMasa,
                        PorcentajeCalculado = dto.AditivoCargaPorcentaje,
                        KilosTeoricos = Math.Round((baseMasa * dto.AditivoCargaPorcentaje) / 100m, 2),
                        EsInsumoFijo = true
                    });
                }
            }

            // Inyección de Brillo
            if (dto.ConBrillo && dto.PorcentajeBrillo > 0)
            {
                string kwBrillo = dto.TipoBrillo == "555" ? "555" : "777";
                var mpBrillo = BuscarInsumoPorPalabras(todasMateriasPrimas, $"CRISTAL {kwBrillo}", $"BRILLO {kwBrillo}", "CRISTAL", "BRILLO");
                if (mpBrillo != null)
                {
                    decimal baseCapa = tolvaCapa == "A" ? kilosTolvaA : response.KilosBrutos;
                    itemsMatriz.Add(new ItemTrabajoInterno
                    {
                        MateriaPrima = mpBrillo,
                        ExtrusoraDestino = tolvaCapa,
                        PorcentajeCalculado = dto.PorcentajeBrillo,
                        KilosTeoricos = Math.Round((baseCapa * dto.PorcentajeBrillo) / 100m, 2),
                        EsInsumoFijo = true
                    });
                }
            }

            // Inyección de UV
            if (dto.AditivoUV && dto.PorcentajeUV > 0)
            {
                var mpUv = BuscarInsumoPorPalabras(todasMateriasPrimas, "UV");
                if (mpUv != null)
                {
                    decimal baseCapa = tolvaCapa == "A" ? kilosTolvaA : response.KilosBrutos;
                    itemsMatriz.Add(new ItemTrabajoInterno
                    {
                        MateriaPrima = mpUv,
                        ExtrusoraDestino = tolvaCapa,
                        PorcentajeCalculado = dto.PorcentajeUV,
                        KilosTeoricos = Math.Round((baseCapa * dto.PorcentajeUV) / 100m, 2),
                        EsInsumoFijo = true
                    });
                }
            }

            // Inyección de Caucho
            if (dto.AditivoCaucho && dto.PorcentajeCaucho > 0)
            {
                var mpCaucho = BuscarInsumoPorPalabras(todasMateriasPrimas, "CAUCHO");
                if (mpCaucho != null)
                {
                    decimal baseMasa = tolvaMasa == "B" ? kilosTolvaB : response.KilosBrutos;
                    itemsMatriz.Add(new ItemTrabajoInterno
                    {
                        MateriaPrima = mpCaucho,
                        ExtrusoraDestino = tolvaMasa,
                        PorcentajeCalculado = dto.PorcentajeCaucho,
                        KilosTeoricos = Math.Round((baseMasa * dto.PorcentajeCaucho) / 100m, 2),
                        EsInsumoFijo = true
                    });
                }
            }

            // Inyección de Estearato (0.08% sobre KilosNetos)
            if (dto.ConEstearato && response.KilosNetos > 0)
            {
                var mpEst = BuscarInsumoPorPalabras(todasMateriasPrimas, "ESTEARATO");
                if (mpEst != null)
                {
                    itemsMatriz.Add(new ItemTrabajoInterno
                    {
                        MateriaPrima = mpEst,
                        ExtrusoraDestino = tolvaMasa,
                        PorcentajeCalculado = 0.08m,
                        KilosTeoricos = Math.Round(response.KilosNetos * 0.0008m, 2),
                        EsInsumoFijo = true
                    });
                }
            }

            // 8. ESCALADO A BOLSAS DE 25 KG DE VIRGEN PARA BATEA (HOJA DE CARGA)
            foreach (var tolva in tolvasNombres)
            {
                var itemsTolva = itemsMatriz.Where(i => i.ExtrusoraDestino == tolva).ToList();
                if (!itemsTolva.Any()) continue;

                decimal kilosVirgenTolva = itemsTolva.Where(i => EsVirgen(i.MateriaPrima)).Sum(i => i.KilosTeoricos);

                if (kilosVirgenTolva > 0)
                {
                    decimal virgenRedondeado = Math.Floor(kilosVirgenTolva / 25m) * 25m;
                    if (virgenRedondeado < 25m) virgenRedondeado = 25m;

                    decimal factorEscala = virgenRedondeado / kilosVirgenTolva;
                    foreach (var item in itemsTolva)
                    {
                        item.KilosBatea = Math.Round(item.KilosTeoricos * factorEscala, 2);
                    }
                }
                else
                {
                    foreach (var item in itemsTolva)
                    {
                        item.KilosBatea = item.KilosTeoricos;
                    }
                }
            }

            response.KilosTotalesBatea = Math.Round(itemsMatriz.Sum(i => i.KilosBatea), 0);

            // 9. AUDITORÍA DE STOCK DISPONIBLE Y ALERTAS DE FÁBRICA
            var mpIds = itemsMatriz.Select(i => i.MateriaPrima.Id).Distinct().ToList();
            var retenidosDict = await _context.Ordenes
                .Where(o => o.Estado != EstadoOrden.Finalizada && o.Estado != EstadoOrden.Cancelada)
                .SelectMany(o => o.Consumos)
                .Where(c => c.MateriaPrimaId.HasValue && mpIds.Contains(c.MateriaPrimaId.Value))
                .GroupBy(c => c.MateriaPrimaId.Value)
                .Select(g => new { MateriaPrimaId = g.Key, Total = g.Sum(c => (decimal?)c.CantidadKilos) ?? 0m })
                .ToDictionaryAsync(x => x.MateriaPrimaId, x => x.Total);

            foreach (var item in itemsMatriz)
            {
                bool esGenerico = item.MateriaPrima.Id >= 990 && item.MateriaPrima.Id <= 999;
                decimal retenido = retenidosDict.TryGetValue(item.MateriaPrima.Id, out var r) ? r : 0m;
                decimal stockLibre = item.MateriaPrima.StockActual - retenido;
                decimal requeridoConTolerancia = AplicarToleranciaStock(item.KilosTeoricos, stockLibre);

                bool faltaStock = !esGenerico && stockLibre < requeridoConTolerancia;
                if (faltaStock)
                {
                    response.HayBloqueoStock = true;
                    response.AlertasStock.Add($"Falta {item.MateriaPrima.Nombre}: Requiere {item.KilosTeoricos:N2} kg (Libre: {stockLibre:N2} kg)");
                }

                response.RecetaCalculada.Add(new ItemRecetaCalculadoDto
                {
                    MateriaPrimaId = item.MateriaPrima.Id,
                    NombreInsumo = item.MateriaPrima.Nombre,
                    ExtrusoraDestino = item.ExtrusoraDestino,
                    Porcentaje = item.PorcentajeCalculado,
                    KilosTeoricos = item.KilosTeoricos,
                    KilosBatea = item.KilosBatea,
                    EsInsumoFijo = item.EsInsumoFijo,
                    EsVirgen = EsVirgen(item.MateriaPrima),
                    ClienteId = item.MateriaPrima.ClienteId ?? 0,
                    ClienteNombre = item.MateriaPrima.Cliente != null ? item.MateriaPrima.Cliente.RazonSocial : string.Empty,
                    SinStockSuficiente = faltaStock
                });
            }

            if (!esBobina && cantidad >= 10)
            {
                int divisor = cantidad >= 200 ? 20 : 10;
                response.AlertasFabrica.Add($"SEPARAR CADA {divisor} LÁMINAS CON UN NYLON.");
            }

            return response;
        }

        // Helpers privados de clasificación de insumos
        private class ItemTrabajoInterno
        {
            public Producto MateriaPrima { get; set; } = null!;
            public string ExtrusoraDestino { get; set; } = "UNICA";
            public decimal PorcentajeOriginal { get; set; }
            public decimal PorcentajeCalculado { get; set; }
            public decimal KilosTeoricos { get; set; }
            public decimal KilosBatea { get; set; }
            public bool EsOriginal { get; set; }
            public bool EsInsumoFijo { get; set; }
        }

        private bool EsColor(Producto mp)
        {
            if (mp.CategoriaInsumoId == 2) return true;
            string n = (mp.Nombre ?? "").ToUpper();
            return n.Contains("COLOR") || n.Contains("MB ") || n.Contains("MASTER") || n.Contains("PIGMENTO");
        }

        private bool EsMolido(Producto mp)
        {
            if (mp.CategoriaInsumoId == 4 || mp.EsScrap) return true;
            string n = (mp.Nombre ?? "").ToUpper();
            return n.Contains("MOLIDO") || n.Contains("SCRAP") || n.Contains("RECUPERADO") || n.Contains("TUTI");
        }

        private bool EsVirgen(Producto mp)
        {
            if (EsMolido(mp) || EsColor(mp)) return false;
            if (mp.CategoriaInsumoId == 1) return true;
            string n = (mp.Nombre ?? "").ToUpper();
            return n.Contains("PAI") || n.Contains("ALTO IMPACTO") || n.Contains("PEAD") ||
                   n.Contains("ABS") || n.Contains("POLIPROPILENO") || n.Contains("PP ") ||
                   n.Contains("FREON") || n.Contains("BASE");
        }

        private Producto? BuscarInsumoPorPalabras(List<Producto> lista, params string[] keywords)
        {
            foreach (var kw in keywords)
            {
                var encontrado = lista.FirstOrDefault(p => (p.Nombre ?? "").ToUpper().Contains(kw.ToUpper()));
                if (encontrado != null) return encontrado;
            }
            return null;
        }

        // =========================================================================
        // MÉTODOS EXISTENTES
        // =========================================================================
        public async Task<object> VerificarStock(NuevaOrdenDto request)
        {
            List<DetalleConsumoDto> itemsParaVerificar = new List<DetalleConsumoDto>();

            if (request.Consumos != null && request.Consumos.Any())
            {
                itemsParaVerificar = request.Consumos;
            }
            else
            {
                var recetaDb = await _context.Formulas
                    .Where(f => f.ProductoTerminadoId == request.ProductoTerminadoId)
                    .ToListAsync();

                if (!recetaDb.Any())
                    return new { posible = true, mensaje = "⚠️ Sin receta definida." };

                itemsParaVerificar = recetaDb.Select(r => new DetalleConsumoDto
                {
                    MateriaPrimaId = r.MateriaPrimaId,
                    CantidadKilos = (request.Kilos * r.Cantidad) / 100M
                }).ToList();
            }

            if (request.ClienteId.GetValueOrDefault() > 0)
            {
                itemsParaVerificar = await AplicarSustitucionFazon(request.ClienteId.Value, itemsParaVerificar);
            }

            var ids = itemsParaVerificar.Select(i => i.MateriaPrimaId).Distinct().ToList();
            var inventario = await _context.Productos.Where(p => ids.Contains(p.Id)).ToListAsync();

            foreach (var item in itemsParaVerificar)
            {
                var mp = inventario.FirstOrDefault(p => p.Id == item.MateriaPrimaId);
                if (mp == null) return new { posible = false, mensaje = $"❌ Error: Insumo ID {item.MateriaPrimaId} no existe." };

                bool esGenerico = mp.Id >= 990 && mp.Id <= 999;

                if (!esGenerico)
                {
                    var retenidoPorOtras = await _context.Ordenes
                        .Where(o => o.Estado != EstadoOrden.Finalizada && o.Estado != EstadoOrden.Cancelada)
                        .SelectMany(o => o.Consumos)
                        .Where(c => c.MateriaPrimaId == mp.Id)
                        .SumAsync(c => (decimal?)c.CantidadKilos) ?? 0;

                    var stockLibre = mp.StockActual - retenidoPorOtras;

                    decimal cantidadAjustada = AplicarToleranciaStock(item.CantidadKilos, stockLibre);

                    if (stockLibre < cantidadAjustada)
                    {
                        return new { posible = false, mensaje = $"❌ Falta {mp.Nombre}. Req: {item.CantidadKilos:N2} - Libre: {stockLibre:N2}" };
                    }
                }
            }
            return new { posible = true, mensaje = "✅ Stock Disponible." };
        }

        public async Task<OrdenProduccion> RegistrarOrden(NuevaOrdenDto request, bool hayStock)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var productoTerminado = await _context.Productos.FindAsync(request.ProductoTerminadoId);
                if (productoTerminado == null) throw new Exception("Producto no encontrado");

                var nuevaOrden = new OrdenProduccion
                {
                    FechaCreacion = DateTime.Now,
                    ProductoId = request.ProductoTerminadoId,
                    ClienteId = request.ClienteId,
                    NumeroPedidoCliente = request.NumeroPedidoCliente,
                    NotaPedido = request.NotaPedido,
                    Cantidad = request.Cantidad,
                    KilosEstimados = request.Kilos,
                    Desperdicio = request.Desperdicio,
                    EsBobina = request.EsBobina,
                    Observacion = request.Observacion,
                    Estado = EstadoOrden.Pendiente,
                    Largo = request.Largo,
                    Ancho = request.Ancho,
                    Color = request.Color,
                    Espesor = request.Espesor,
                    ConBrillo = request.ConBrillo,
                    LlevaFilm = request.LlevaFilm,
                    EsGofrado = request.EsGofrado,
                    AditivoUV = request.AditivoUV,
                    TipoCorona = request.TipoCorona,
                    Consumos = new List<ConsumoOrden>()
                };

                List<DetalleConsumoDto> consumosCalculados = request.Consumos;

                if (consumosCalculados == null || !consumosCalculados.Any())
                {
                    var recetaDb = await _context.Formulas.Where(f => f.ProductoTerminadoId == request.ProductoTerminadoId).ToListAsync();
                    consumosCalculados = recetaDb.Select(r => new DetalleConsumoDto
                    {
                        MateriaPrimaId = r.MateriaPrimaId,
                        CantidadKilos = (request.Kilos * r.Cantidad) / 100M
                    }).ToList();
                }

                if (request.ClienteId.GetValueOrDefault() > 0)
                {
                    consumosCalculados = await AplicarSustitucionFazon(request.ClienteId.Value, consumosCalculados);
                }

                if (consumosCalculados.Any())
                {
                    foreach (var item in consumosCalculados)
                    {
                        var mp = await _context.Productos.FindAsync(item.MateriaPrimaId);
                        decimal stockActualMP = mp?.StockActual ?? 0;

                        decimal cantidadFinal = AplicarToleranciaStock(item.CantidadKilos, stockActualMP);

                        nuevaOrden.Consumos.Add(new ConsumoOrden
                        {
                            MateriaPrimaId = item.MateriaPrimaId,
                            CantidadKilos = cantidadFinal
                        });
                    }
                }

                _context.Ordenes.Add(nuevaOrden);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return nuevaOrden;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<List<ItemFormulaVisualDto>> ObtenerRecetaProyectada(int productoId, int clienteId, decimal kilosAProducir)
        {
            var recetaDb = await _context.Formulas
                .Include(f => f.MateriaPrima)
                .Where(f => f.ProductoTerminadoId == productoId)
                .ToListAsync();

            var consumosOriginales = recetaDb.Select(r => new DetalleConsumoDto
            {
                MateriaPrimaId = r.MateriaPrimaId,
                CantidadKilos = (kilosAProducir * r.Cantidad) / 100M
            }).ToList();

            var consumosFinales = await AplicarSustitucionFazon(clienteId, consumosOriginales);

            var listaVisual = new List<ItemFormulaVisualDto>();

            for (int i = 0; i < consumosOriginales.Count; i++)
            {
                var original = consumosOriginales[i];
                var final = consumosFinales[i];
                bool esSustitucion = original.MateriaPrimaId != final.MateriaPrimaId;

                string nombreFinal = "";
                if (esSustitucion)
                {
                    var mpNueva = await _context.Productos.FindAsync(final.MateriaPrimaId);
                    nombreFinal = mpNueva?.Nombre ?? "Material Sustituto";
                }
                else
                {
                    var mpOriginal = recetaDb.First(r => r.MateriaPrimaId == original.MateriaPrimaId).MateriaPrima;
                    nombreFinal = mpOriginal.Nombre;
                }

                listaVisual.Add(new ItemFormulaVisualDto
                {
                    MateriaPrimaId = final.MateriaPrimaId,
                    Nombre = nombreFinal,
                    CantidadRequerida = final.CantidadKilos,
                    EsSustitucion = esSustitucion
                });
            }

            return listaVisual;
        }
    }
}