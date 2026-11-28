# Calibrar template — VEBRAM 0.5.28

O calibrador adapta a classificação da memória gráfica e a escolha/preenchimento do carimbo aos tipos carregados no projeto. Ele não transforma qualquer template em um template inteiramente compatível com o projeto legal.

Abra **Projeto legal > Ferramentas > Calibrar template** em um projeto RVT editável.

## Pisos da memória

A lista mostra os tipos de piso do Revit, começando pelos usados no modelo, com a quantidade de elementos. A opção Automático conserva as regras anteriores por nome. Você pode confirmar uma classe diferente sem renomear ou modificar a geometria dos pisos.

As classes são área interna, área externa, garagem coberta, deck, piscina, calçada/passeio e gramado. Laje estrutural/radier fica oculta apenas na memória gerada, fora das somas. Fora da classificação deixa o piso sem classe e sem cor aplicada pelo gerador.

Uma escolha explícita prevalece sobre o nome e sobre a inferência de garagem por ambiente. Ela vale para todos os pisos daquele tipo, em todos os pavimentos. Classes representam usos físicos, sem definir índices ou critérios municipais. A taxa de ocupação não foi alterada.

Depois de salvar o perfil, gere ou atualize a memória dos pavimentos desejados. Salvar o perfil não refaz desenhos existentes automaticamente.

## Carimbo

Escolha uma família/tipo de carimbo já carregada. O organizador usa essa escolha ao criar folhas novas; as existentes conservam seus carimbos. A prévia continua permitindo ajustes de formato e posição.

Se a combinação automática de folhas com o carimbo calibrado produzir uma sobreposição na conferência nativa, o plugin reverte essa tentativa e recalcula sem juntar as folhas. A prévia explica a alternativa e mostra o conjunto separado que será aplicado, preservando as escalas e todas as verificações de limites. Não tenta encaixar retirando cotas nem diminuindo a escala.

Associe os campos do VEBRAM aos parâmetros de texto editáveis de **Informações do projeto** ou da **folha**. Parâmetros compartilhados são identificados pelo GUID; parâmetros nativos, pelo identificador do Revit; outros parâmetros, pelo nome exato, recusando nomes duplicados ambíguos. Cada campo deve ter um destino diferente. Número/nome da folha, classificação ARQ e identificadores IFC não são destinos do carimbo.

Depois de salvar, abra **Preparar entregáveis > Dados do carimbo** para preencher. Campos do projeto são globais; campos da folha são gravados nas LEG e herdados pelas novas folhas. Rótulos da família precisam estar associados aos parâmetros escolhidos.

## Reutilizar

Salvar neste projeto grava o perfil dentro do RVT. Salve também o arquivo Revit para manter a configuração após fechar. Exportar perfil cria um JSON para outro projeto; Importar perfil preenche a janela sem aplicar até confirmar Salvar neste projeto. Cancelar mantém a configuração anterior.

Tipos ausentes são informados e preservados no perfil exportado para reutilização. Carimbo/parâmetro ausente aparece como indisponível; carregue a família ou refaça a associação. O organizador informa quando não encontra o carimbo escolhido ou não reconhece suas faixas laterais. Campos indisponíveis são relatados ao preencher os dados.

## Limites desta etapa

- Não altera nem salva o template RTE. O comando recusa um RTE aberto diretamente.
- Não carrega famílias externas nem edita rótulos de famílias automaticamente.
- Não associa parâmetros de instância/tipo do próprio carimbo; os destinos são projeto e folha.
- Não redesenha faixas laterais, histórico ou o rótulo número/total de qualquer família personalizada. Confira a prévia; a leitura dessas regiões ainda depende da família.
- Mantém o contrato ARQ existente para vistas, folhas e outros geradores. A classificação geral de paredes, portas, janelas e níveis não é calibrada nesta etapa.
- No teste de Lucas, o Nível 2 contém apenas a laje estrutural, sem piso de acabamento separado. Mantê-la como estrutura produz memória sem área de acabamento nesse pavimento. Nenhum acabamento foi inventado ou modelado para preencher a legenda.

## Validação

Compilar com Revit fechado e rodar Arithmetic e SheetPacking. A rotina `validation/template_calibration_native.py` testa as chamadas de produção dentro de uma cópia TESTE_CALIBRADOR da casa de Lucas. Executar por pyRevit primeiro em dry run, depois efetivamente. Não salva/exporta o RVT; a gravação final é feita pela interface. Ela valida perfil, rejeições de entrada, classificação, preenchimento/herança de campos e criação temporária de folha com outra família, restaurando os dados temporários e verificando pisos e avisos.

![Pisos da memória](calibrador-template/01_pisos.png)

![Carimbo e campos](calibrador-template/02_carimbo.png)
