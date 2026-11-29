# Passagem — VEBRAM, 29/11/2026

Lucas pediu encerrar esta rodada e continuar em conversa nova. Não reiniciar as antigas baterias de casas, não modelar algo para forçar o plugin a passar e não iniciar novo escopo sem sua orientação.

## Estado atual

- Repositório: `lucasfilipemuniz12/automacao-arquitetonica-revit`.
- Main oficial: `6f0aedcaf4750308d963f7052d6f61849974fc20`, beta do projeto legal anterior à calibração.
- Proposta em andamento: branch `codex/calibrar-template`, PR #20 (rascunho). https://github.com/lucasfilipemuniz12/automacao-arquitetonica-revit/pull/20
- Checkout: `C:\Users\lucas\OneDrive\Área de Trabalho\ARQ TESTE\vebram-calibrar-template`.
- Versão 0.5.30 instalada: `D:\lucas\VEBRAM\Revit2026\current\Vebram.Revit.dll`. SHA-256 `8441C9C295386953BC853F80D7CA383C4BD43F52F897B05CCAAD3AFFB03977BB`.
- Revit 2026 aberto, última sessão PID 24532 (redescobrir se mudou). Somente cópias de teste; ambas salvas e sem alterações pendentes na conferência final.

## O que foi entregue

Calibrar template: classes de piso, escolha de carimbo e associação de campos de projeto/folha, perfil no RVT e JSON. Preparar meu template: diagnóstico, escolhas de fontes, referências ausentes, parâmetros, primeira LEG, cotas e escala. Uso manual e IA compartilham `ProjectSetup.Inspect/Preview/Apply`, com candidatos reais e UniqueIds.

0.5.30 concluiu as três pendências de 0.5.29: cortes com geometria, regressão curta na casa e referências adicionais além de dois pavimentos. Novos nomes de planta/cobertura seguem o nível real; nomes legados ficam preservados. Corrigida herança de estado do gerador nas cópias e mantidas memórias distintas por andar.

Leia `docs/RESULTADO_PREPARACAO_0530.md`, depois `docs/PREPARACAO_GUIADA_TEMPLATE.md` e `docs/CALIBRADOR_TEMPLATE.md` apenas conforme necessário. Validação: Arithmetic 48; SheetPacking 2.939; casa 25 casos com aplicação de duas folhas; terceiro nível em projeto vazio 14 casos. JSONs e PNGs em `docs/preparacao-0530/`.

Testes salvos em `C:\Users\lucas\OneDrive\Área de Trabalho\ARQ TESTE\Teste_Preparacao_0530_20261129`: TESTE_CASA_0530.rvt e TESTE_GENERICO_0530.rvt. O genérico só tem nível/vista adicionais, sem geometria de edificação. A casa conserva 8 avisos antigos; nenhum novo. O Nível 2 só tem laje estrutural, portanto a memória não inventa acabamento.

## Próxima decisão

Lucas quer adaptar o plugin aos templates dos clientes, utilizável manualmente e opcionalmente por IA. Pretende vender curso e skill. Esta rodada entrega a base de preparação/calibração; a skill comercial não foi criada. Esperar sua próxima prioridade. Não declarar compatibilidade universal: carimbos próprios ainda exigem conferência e a calibração não cobre todas as famílias/categorias possíveis. Não fazer merge da PR #20 automaticamente.

## Regras de trabalho

Falar português simples, mostrar telas reais quando útil e economizar validações. Mensagens novas durante trabalho normalmente complementam a tarefa. Instalar só com Revit fechado; nunca fechar alterações não salvas sem autorização. Testes apenas em cópias RVT, nunca dentro do RTE. Não inventar medidas/índices nem alterar TO. Lucas trabalha remoto e autorizou clicar Carregar uma vez para a DLL VEBRAM do caminho fixo; não persistir alterações de segurança. Originais e templates devem permanecer intactos.
