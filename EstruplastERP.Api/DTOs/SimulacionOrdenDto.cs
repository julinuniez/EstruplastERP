using System.Collections.Generic;

namespace EstruplastERP.Api.Dtos
{
    public class SimulacionRequestDto
    {
        public int ProductoId { get; set; }
        public int? ClienteId { get; set; }

        // Dimensiones y Formato
        public bool EsBobina { get; set; }
        public decimal KilosPorBobina { get; set; }
        public decimal Largo { get; set; }
        public decimal Ancho { get; set; }
        public decimal Espesor { get; set; }
        public int Cantidad { get; set; } = 1;
        public decimal MermaPorcentaje { get; set; } = 8m;

        // Coextrusión
        public decimal PorcentajeTolvaA { get; set; } = 100m;
        public decimal PorcentajeTolvaB { get; set; } = 0m;
        public decimal PorcentajeTolvaC { get; set; } = 0m;

        // Química, Color y Aditivos
        public string ModoSalida { get; set; } = "NORMAL"; // "NORMAL" o "NATURAL"
        public int? MasterbatchId { get; set; }
        public decimal AditivoCargaPorcentaje { get; set; }
        public bool ConBrillo { get; set; }
        public string TipoBrillo { get; set; } = "777"; // "777" o "555"
        public decimal PorcentajeBrillo { get; set; }
        public bool AditivoUV { get; set; }
        public decimal PorcentajeUV { get; set; }
        public bool AditivoCaucho { get; set; }
        public decimal PorcentajeCaucho { get; set; }
        public bool ConEstearato { get; set; }

        // Lote Fazón o Modificaciones Manuales de la tabla
        public int? LoteFazonId { get; set; }
        public List<ItemRecetaManualDto> ItemsModificados { get; set; } = new();
    }

    public class ItemRecetaManualDto
    {
        public int MateriaPrimaId { get; set; }
        public decimal Porcentaje { get; set; }
        public string ExtrusoraDestino { get; set; } = "UNICA";
        public bool EsOriginal { get; set; }
    }

    public class SimulacionResponseDto
    {
        // Totales Calculados
        public decimal LargoCalculado { get; set; }
        public decimal KilosPorBobinaCalculado { get; set; }
        public decimal KilosNetos { get; set; }
        public decimal KilosBrutos { get; set; }
        public decimal KilosTotalesBatea { get; set; } // Suma real tras redondeo a bolsas de 25kg
        public int PalletsSugeridos { get; set; }

        // Validaciones de Negocio
        public bool EspesorValido { get; set; } = true;
        public string? ErrorValidacion { get; set; }
        public bool HayBloqueoStock { get; set; }
        public List<string> AlertasStock { get; set; } = new();
        public List<string> AlertasFabrica { get; set; } = new();

        // Receta lista para dibujar en HojaImpresion.vue y guardar en BD
        public List<ItemRecetaCalculadoDto> RecetaCalculada { get; set; } = new();
    }

    public class ItemRecetaCalculadoDto
    {
        public int MateriaPrimaId { get; set; }
        public string NombreInsumo { get; set; } = string.Empty;
        public string ExtrusoraDestino { get; set; } = "UNICA";
        public decimal Porcentaje { get; set; }
        public decimal KilosTeoricos { get; set; } // Sin redondeo de bolsa (para descuento exacto de OP)
        public decimal KilosBatea { get; set; }    // Redondeado a múltiplos de 25kg de virgen (para Hoja de Carga)
        public bool EsInsumoFijo { get; set; }
        public bool EsVirgen { get; set; }
        public int ClienteId { get; set; }
        public string ClienteNombre { get; set; } = string.Empty;
        public bool SinStockSuficiente { get; set; }
    }
}