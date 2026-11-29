# Preparação guiada — 0.5.30

Retomada concluída em 29/11: referências adicionais por pavimento, cortes e regressão na casa. Leia o [resultado 0.5.30 e seus limites](RESULTADO_PREPARACAO_0530.md). O histórico de 0.5.29 abaixo foi mantido para rastreabilidade.

Abra **Projeto legal > Ferramentas > Preparar meu template** em uma cópia RVT local.

1. **Conferir:** identifica parâmetros ausentes ou incompatíveis, referências, carimbo, estilos, pisos e pendências de legislação. “Pronto” significa que aquela base existe, não que os desenhos estejam gerados ou aprovados.
2. **Escolher referências:** escolha plantas e cortes do seu projeto, com seus próprios nomes. O VEBRAM cria cópias de referência sem detalhamento; não renomeia as fontes nem muda suas escalas, modelos de vista ou recortes. Referências existentes são mantidas. A opção de Q04 cria uma tabela nativa de ambientes com número, nome, área e nível. O quadro urbanístico recebe apenas uma vista-base.
3. **Carimbo e cotas:** escolha o carimbo carregado, crie a primeira LEG quando necessário e escolha o estilo de cota/unidade e a escala das próximas gerações.

Use **Ver o que será feito** antes de **Aplicar preparação**. Salve o RVT para manter a configuração. **Pisos e carimbo** abre o calibrador da etapa anterior. **Salvar diagnóstico** exporta JSON com pendências e candidatos reais, incluindo identificadores das vistas e dos tipos.

## Uso manual e com IA

A janela chama exatamente os mesmos serviços públicos que uma integração pode chamar no contexto válido da API do Revit:

- `ProjectSetup.Inspect(Document)` retorna `ProjectReadiness`, esquema `vebram.project-readiness.v1`, com `Checks` e `Candidates`. As chaves e estados são estáveis; nomes e identificadores vêm do projeto.
- `ProjectSetup.Preview(Document, ProjectSetupRequest)` valida a seleção e lista as operações sem criar elementos.
- `ProjectSetup.Apply(Document, ProjectSetupRequest)` revalida e aplica numa única transação; uma falha reverte a preparação.
- `ProjectSetup.Json(ProjectReadiness)` produz o relatório usado pela janela e pela IA.

`ProjectSetupRequest` contém `Sources` (pares Key/SourceUniqueId), `AddParameters`, `CreateAreaSchedule`, `CreateUrbanisticView`, `TitleType`, `CreateFirstSheet`, `DimensionType` e `Scale`. Os identificadores são UniqueId do documento conectado. Consulte `ProjectSetup.SourceKeys(doc)` para as chaves aceitas: planta-1, planta-2 e referências adicionais conforme os níveis disponíveis, além de cobertura, situacao, corte-a e corte-b. As escalas iniciais aceitas são 50, 100 e 200. A integração ainda precisa de uma conexão com o Revit, como pyRevit; a skill não cria essa conexão sozinha.

A IA deve apresentar as escolhas ambíguas ao usuário. O serviço recusa função repetida, duas plantas para o mesmo pavimento, fontes de tipo incompatível, estilos inválidos, ausência de carimbo ao criar a primeira folha e conflitos nos parâmetros. Não cria ou corrige silenciosamente vínculos existentes incompatíveis. Não preenche regras municipais.

## Validação desta etapa

Projeto novo criado pela interface a partir de `Default_M_ENU.rte`, da Autodesk, e salvo como `TESTE_PREPARACAO_GENERICO.rvt`. Nenhuma edição ou gravação foi feita no RTE; seu SHA-256 ficou igual.

- Compilação: zero erros e avisos. Arithmetic: 48. SheetPacking: 2.933.
- `validation/project_setup_native.py`: **41 verificações passaram**, incluindo prévia sem alterações, criação de parâmetros e referências, preservação das fontes, carimbo A0 metric sem família ARQ, repetição sem duplicatas e recusa de vínculos incompatíveis. Executadas com reversão, run `6fc7d54ac38e`.
- Depois, a preparação foi **aplicada pela janela manual** e o RVT foi salvo. Plantas originais Level 1/Level 2 mantidas, primeira LEG com A0 metric, parâmetros, quatro referências de plantas e bases de quadros criados. Zero avisos antes/depois; sem geometria de edificação criada.
- A conferência final encontrou o RVT salvo, sem alterações pendentes. Relatório em `preparacao-guiada/validacao.json`.

## Histórico da pausa em 0.5.29

Trabalho encerrado em ponto seguro a pedido de Lucas por restar cerca de 9% da franquia. Versão 0.5.29 instalada em `D:\lucas\VEBRAM\Revit2026\current`. DLL SHA-256: `8D646FC1512D94138B6D943AC144574FF75EBB93672C06A5797D56F69FFB8D90`.

Pendências registradas naquela pausa, anteriores à retomada 0.5.30:

- Esta etapa mantém duas referências de plantas legais. Ampliar para quantidade variável de pavimentos.
- Cortes precisam de vistas-fonte existentes; o template padrão vazio não tem cortes, então eles ficaram corretamente pendentes. Conferir clonagem/preparação de cortes num projeto com geometria na retomada.
- A cobertura ainda usa um nome interno herdado do catálogo, com “Nível 3”, mesmo que a fonte escolhida pertença a outro nível. O nível real da cópia é o da fonte; revisar esse rótulo legado.
- O projeto padrão está vazio. A criação das bases foi validada, mas não foi rodada nele a geração gráfica completa de uma casa. Falta a regressão curta da nova preparação na cópia da casa de Lucas.
- Carimbos personalizados exigem conferência de rótulos, espaços e total de folhas; não foi alterada essa limitação.
- A preparação não cria pisos de acabamento, não modela a casa e não define índices urbanísticos. Esses itens ficam pendentes até haver modelagem e dados fornecidos.

## Telas reais

![Conferência inicial](preparacao-guiada/01_conferir_antes.png)

![Fontes com nomes do template Autodesk](preparacao-guiada/02_referencias.png)

![Carimbo e cotas próprios](preparacao-guiada/03_carimbo_cotas.png)

![Prévia das operações](preparacao-guiada/04_previa.png)

![Preparação aplicada pela janela](preparacao-guiada/05_conferir_depois.png)
