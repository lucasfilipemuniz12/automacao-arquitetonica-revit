# Preparação de templates — resultado 0.5.30

29/11/2026. Continuação da PR #20, branch `codex/calibrar-template`. Compilada e instalada com o Revit fechado em `D:\lucas\VEBRAM\Revit2026\current\Vebram.Revit.dll`. SHA-256 da DLL: `8441C9C295386953BC853F80D7CA383C4BD43F52F897B05CCAAD3AFFB03977BB`. A main não foi alterada.

## Concluído nesta rodada

- A preparação oferece referências de plantas conforme os níveis disponíveis, sem limite fixo de dois pavimentos. Catálogo, diagnóstico, gerador e organizador reconhecem essas referências adicionais. O arranjo legado fixo do V02 recusa conjuntos maiores e orienta usar Organizar folhas.
- Referências novas de planta e cobertura recebem o nome do nível real da fonte. As antigas conservam seus nomes, inclusive a cobertura legada com “Nível 3”. Não há migração silenciosa de nomes.
- Referências de preparação podem ser renomeadas pelo usuário: o plugin as encontra pelo identificador que gravou, recusando duplicidades ambíguas. Memórias de diferentes andares continuam distintas, mesmo compartilhando a identidade do gerador.
- Ao clonar uma vista, a cópia limpa não herda o estado antigo do gerador que aponta para anotações da fonte. As vistas-fonte permanecem preservadas.

## Verificação na casa de Lucas

Somente `Teste_Preparacao_0530_20261129\TESTE_CASA_0530.rvt`. Fonte: cópia da rodada beta anterior, sem modificar a modelagem ou dados cadastrais/urbanísticos.

**25 verificações passaram**, primeiro com reversão (`ce405c02a54a`) e depois aplicadas (`a981c4dfe7a3`). Incluíram preparação sem duplicatas, clonagem/preparação real de corte, preservação das fontes, regeneração das duas plantas/memórias, cortes A/B, Q04, cobertura e prévia/aplicação do organizador com conferência nativa de limites/sobreposição.

A simulação de um corte do cliente foi temporária e sempre revertida. Não ficaram cortes de teste ou anotações manuais na casa.

| Produto | Resultado |
|---|---|
| Planta Nível 1 | 8 cotas geradas |
| Planta Nível 2 | 9 cotas geradas |
| Corte A | 5 cotas geradas |
| Corte B | 8 cotas geradas |
| Memórias | Duas vistas distintas mantidas na distribuição |
| Folhas | LEG-01/02 e LEG-02/02; escalas existentes preservadas |
| Avisos do Revit | 8 antes e 8 depois, preexistentes |
| Modelagem e fontes | Identidades, tipos, limites e vistas-fonte preservados |

As duas folhas foram exportadas e conferidas visualmente. Na LEG-02, as memórias, cortes, plantas, cobertura e fachadas ficaram separados, com os títulos e legendas fora dos desenhos. A distribuição usa duas folhas grandes; não houve redução automática das escalas. Isso é regressão da preparação, não nova certificação dimensional de cada cota ou emissão legal.

A memória do Nível 2 continua com 0,00 m² de acabamento classificado: esse nível da casa só tem laje estrutural. Não foi inventado acabamento para preencher a memória. Implantação, situação e fachadas presentes foram reaproveitadas; não foram regeneradas nesta rodada.

![LEG-01](preparacao-0530/LEG-01.png)

![LEG-02](preparacao-0530/LEG-02.png)

## Terceiro pavimento em projeto Autodesk

Somente `Teste_Preparacao_0530_20261129\TESTE_GENERICO_0530.rvt`, cópia do projeto vazio preparado em 0.5.29 a partir de `Default_M_ENU.rte`.

**14 verificações passaram**, com reversão (`89adf709e78a`) e aplicadas (`90399eb65677`). Criados apenas um nível e uma vista de teste, usando o espaçamento dos níveis já existentes. A janela mostrou a terceira referência; a preparação criou a cópia, repetiu sem duplicar, resolveu a referência pelo nível e após renomeá-la, e o organizador informou que falta gerar seu desenho. Zero avisos, zero pisos de edificação.

Este caso valida a configuração de um pavimento adicional. Não equivale a gerar a documentação completa de uma casa de três andares.

![Referência adicional na janela real](preparacao-0530/03_referencias_adicionais.png)

## Compilação e preservação

- Compilação final: zero erros e zero avisos, com binlog local.
- Arithmetic: 48 testes passaram. SheetPacking: 2.939 passaram, incluindo seis verificações novas para plantas adicionais nos dois perfis.
- As duas cópias foram salvas pela interface. Conferência final: ambas sem alterações pendentes; Revit ficou aberto.
- SHA-256 da casa-fonte permaneceu `0C46E32A43A7AB6214659E2DCF99C2662A0CDB4592D1D22D7014E7CF1CE740CB`.
- SHA-256 do projeto genérico-fonte permaneceu `66BA8BE87B6B6AB4E359BE8106A022F579A4D2D5FCF7817CD0626688B50B30EE`.
- SHA-256 do RTE Autodesk permaneceu `BA95CBE001C4B43AE32B9CAFF70A9DEDC344899CACDDF12A6661DAFEE8C53290`.

## Limites que permanecem

Preparar um projeto e calibrar pisos/carimbo já funciona manualmente e pela mesma API para IA. Não há garantia para todos os templates. Carimbos personalizados ainda precisam ter seus rótulos, regiões e campos conferidos. O calibrador não altera famílias nem cobre parâmetros do próprio tipo/instância do carimbo. O contrato de classificação ARQ é instalado no projeto; paredes/esquadrias arbitrárias não recebem calibração geral nesta etapa.

Legislação, lote e critérios municipais exigem dados e fontes fornecidos pelo projetista. A preparação não modela a casa, não cria acabamento e não altera o cálculo de TO. Não foi criada nesta rodada uma skill comercial de configuração por IA; os serviços e diagnósticos que ela poderá usar estão disponíveis.

Os quatro JSONs em `preparacao-0530/` e os scripts em `validation/` registram os casos executados. A PR #20 continua como rascunho, sem merge.
