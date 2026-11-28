# Resultado — Calibrador de template 0.5.28

28/11/2026. Branch nova `codex/calibrar-template`, baseada na main `6f0aedc`. Instalada no caminho fixo `D:\lucas\VEBRAM\Revit2026\current\Vebram.Revit.dll`, com Revit fechado e backup da instalação anterior. Esta entrega é uma proposta nova; não foi incorporada à main.

## Funcionou

- Abertura em **Projeto legal > Ferramentas > Calibrar template**.
- Leitura dos tipos de piso existentes, com sugestões e quantidade usada no modelo.
- Escolha explícita da classe, sem renomear tipos ou mudar a modelagem.
- Gravação do perfil no RVT, reabertura da janela e manutenção das escolhas após fechar/reabrir o Revit.
- Exportação e reimportação do perfil pela interface.
- Cor e soma da memória obedecem à classe escolhida. No teste temporário, o piso interno foi tratado como externo, medindo 60,99 m². Depois foi restaurado como interno.
- Escolha do carimbo já carregado. Uma folha temporária usou a família A1 métrico, enquanto as folhas existentes conservaram as famílias ARQ.
- Gravação dos dados no parâmetro associado e herança desse campo por folha na criação de outra LEG. Valores temporários foram revertidos.
- Recusa de classes inválidas, campos desconhecidos, destinos repetidos e parâmetros reservados do plugin/número da folha.
- Prévia e aplicação completas com carimbo diferente, conservando as escalas e a conferência de limites/sobreposições.

## Aviso encontrado e tratado

Na combinação automática, misturar as famílias ARQ e A1 métrico levou a uma sobreposição detectada na conferência final. A tentativa foi revertida. A versão final recalcula sem juntar as folhas e informa essa alternativa na prévia.

O teste da versão instalada produziu LEG-01 a LEG-05, sendo a quinta nova, com A1 métrico e Q04 na área principal. A prévia informou que as faixas laterais dessa família não foram reconhecidas. A aplicação passou pelas verificações nativas. Toda a distribuição experimental foi revertida pelo teste; ela não substituiu a organização salva de quatro folhas da cópia.

As regiões e os rótulos de qualquer carimbo personalizado ainda precisam de conferência. O calibrador não redesenha a família nem associa automaticamente o rótulo número/total de todas as famílias.

## Memória do segundo pavimento

O Nível 2 desta casa tem uma laje estrutural e não tem piso de acabamento separado. A classe automática continua sendo estrutura, fora da soma. Por isso sua memória apresenta 0,00 m² de pisos de acabamento classificados. Não foi criado piso nem foi renomeada a laje para obter uma área artificial.

A classificação explícita vale para todos os elementos do mesmo tipo em todos os níveis. Confira essa escolha antes de reaproveitar um tipo estrutural como acabamento.

## Verificações

| Verificação | Resultado |
|---|---|
| Compilação .NET/Revit 2026 | Passou, zero erros e zero avisos |
| Arithmetic | 48 passaram |
| SheetPacking | 2.933 passaram |
| Integração do calibrador no Revit | 18 passaram na compilação instalada |
| Prévia, alternativa e aplicação no Revit | 5 passaram; aplicação efetivamente executada e revertida |
| Avisos do modelo | 8 antes e 8 depois |
| Pisos: identidade, tipo, nível e área | Iguais antes/depois |
| Arquivo fonte da cópia | SHA-256 preservado |

Os scripts de teste usam a API do próprio plugin. A distribuição experimental foi testada primeiro com reversão, mantendo a geometria e a organização anterior. As memórias e o perfil foram salvos na cópia pela interface do Revit.

DLL instalada, SHA-256: `A418F3B933AFC9B9338D42327EFB9CB695801BE7025213CF7A505A33B4DC101C`.

Fonte da cópia, SHA-256 antes/depois: `0C46E32A43A7AB6214659E2DCF99C2662A0CDB4592D1D22D7014E7CF1CE740CB`.

Cópia usada: `Teste_Calibrador_20261128\TESTE_CALIBRADOR.rvt`. Nenhum teste foi executado no original ou no template RTE. Não foi alterado o cálculo da taxa de ocupação.

## Limites

Esta etapa calibra os pisos da memória e os campos de texto/carimbo das folhas novas. Não migra automaticamente todo o contrato de um template desconhecido. Paredes, esquadrias, organização de vistas, histórico e geometria do carimbo continuam sujeitos às regras existentes. Os destinos dos campos são Informações do projeto ou Folha, não parâmetros de instância/tipo do próprio bloco de carimbo.

Não foi repetida a bateria CT03/Sobrado/CT04; a validação focou a cópia da casa de Lucas e esta funcionalidade. [Uso e limites detalhados](CALIBRADOR_TEMPLATE.md). [Resultados nativos](calibrador-template/validacao.json). [Perfil de exemplo](calibrador-template/perfil-exemplo.json).

## Imagens reais

![Pisos da memória](calibrador-template/01_pisos.png)

![Carimbo e associações](calibrador-template/02_carimbo.png)

![Memória do térreo, 60,99 m²](calibrador-template/03_memoria_terreo.png)

![Memória do Nível 2, estrutura fora da soma](calibrador-template/04_memoria_nivel2.png)
