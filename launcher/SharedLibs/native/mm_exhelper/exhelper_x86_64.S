.intel_syntax noprefix

#define _UA_SEARCH_PHASE   1
#define _UA_CLEANUP_PHASE  2
#define _UA_HANDLER_FRAME  4
#define _UA_FORCE_UNWIND   8

#define _URC_CONTINUE_UNWIND 8
#define _URC_HANDLER_FOUND   6
#define _URC_INSTALL_CONTEXT 7

#define DW_REG_r15 15

.data
.p2align 3
.LSDA_none:
    .long 0
.LSDA_mton:
    .long .L_emtn_landingpad - .LSDA_mton
_ref_personality:
    .quad _personality

.bss
.p2align 3
tlskey:
    .space 8

.section .init_array,"aw",@init_array
.quad _eh_init_tlskey

.text

_eh_init_tlskey:
    push rbp
    mov rbp, rsp
    lea rdi, [rip + tlskey]
    mov rsi, qword ptr [rip + free@GOTPCREL]
    call pthread_key_create@PLT
    pop rbp
    ret

.global eh_get_exception_ptr
.type eh_get_exception_ptr, @function
eh_get_exception_ptr:
    push rbp
    mov rbp, rsp
    push rcx
    push rdx
    push rsi
    push rdi
    push r8
    push r9
    push r10
    push r11

    mov edi, dword ptr [rip + tlskey]
    call pthread_getspecific@PLT
    test rax, rax
    jnz .L_get_ret

    mov rdi, 8
    call malloc@PLT
    mov qword ptr [rax], 0
    push rax
    sub rsp, 8
    mov edi, dword ptr [rip + tlskey]
    mov rsi, rax
    call pthread_setspecific@PLT
    add rsp, 8
    pop rax

.L_get_ret:
    pop r11
    pop r10
    pop r9
    pop r8
    pop rdi
    pop rsi
    pop rdx
    pop rcx
    pop rbp
    ret
.size eh_get_exception_ptr, .-eh_get_exception_ptr

.global eh_managed_to_native
.type eh_managed_to_native, @function
eh_managed_to_native:
    .cfi_startproc
    .cfi_personality 0x9b, _ref_personality
    .cfi_lsda 0x1b, .LSDA_mton
    push rbp
    .cfi_def_cfa_offset 16
    .cfi_offset rbp, -16
    mov rbp, rsp
    .cfi_def_cfa_register rbp
    push r15
    .cfi_offset r15, -24
    sub rsp, 8

    call rax

    add rsp, 8
    pop r15
    pop rbp
    ret

.L_emtn_landingpad:
    call eh_get_exception_ptr
    mov qword ptr [rax], r15
    xor eax, eax
    add rsp, 8
    pop r15
    pop rbp
    ret
    .cfi_endproc
.size eh_managed_to_native, .-eh_managed_to_native

.global eh_native_to_managed
.type eh_native_to_managed, @function
eh_native_to_managed:
    .cfi_startproc
    .cfi_personality 0x9b, _ref_personality
    .cfi_lsda 0x1b, .LSDA_none
    push rbp
    .cfi_def_cfa_offset 16
    .cfi_offset rbp, -16
    mov rbp, rsp
    .cfi_def_cfa_register rbp

    mov r11, rax
    call eh_get_exception_ptr
    mov qword ptr [rax], 0
    mov rax, r11

    call rax

    mov r11, rax
    call eh_get_exception_ptr
    mov rax, qword ptr [rax]
    xchg rax, r11
    test r11, r11
    jnz .L_do_rethrow

    pop rbp
    ret

.L_do_rethrow:
    mov rdi, r11
    call _Unwind_RaiseException@PLT
    int3
    .cfi_endproc
.size eh_native_to_managed, .-eh_native_to_managed

.type _personality, @function
_personality:
    .cfi_startproc
    push rbp
    .cfi_def_cfa_offset 16
    .cfi_offset rbp, -16
    mov rbp, rsp
    .cfi_def_cfa_register rbp
    push rbx
    .cfi_offset rbx, -24
    push r12
    .cfi_offset r12, -32
    push r13
    .cfi_offset r13, -40
    push r14
    .cfi_offset r14, -48

    # rdi=version, rsi=actions, rdx=exClass, rcx=exObj, r8=context
    mov r12, rsi   # actions
    mov r13, rcx   # exceptionObject
    mov r14, r8    # context

    test r12, _UA_FORCE_UNWIND
    jz .L_pers_process
    mov eax, _URC_CONTINUE_UNWIND
    jmp .L_pers_ret

.L_pers_process:
    mov rdi, r14
    call _Unwind_GetLanguageSpecificData@PLT
    test rax, rax
    jz .L_pers_no_handler
    movsxd rbx, dword ptr [rax]

    test r12, _UA_SEARCH_PHASE
    jz .L_pers_handler_phase
    test ebx, ebx
    jz .L_pers_no_handler
    mov eax, _URC_HANDLER_FOUND
    jmp .L_pers_ret

.L_pers_no_handler:
    mov eax, _URC_CONTINUE_UNWIND
    jmp .L_pers_ret

.L_pers_handler_phase:
    test r12, _UA_HANDLER_FRAME
    jz .L_pers_no_handler

    add rax, rbx
    mov rdi, r14
    mov rsi, rax
    call _Unwind_SetIP@PLT

    mov rdi, r14
    mov rsi, DW_REG_r15
    mov rdx, r13
    call _Unwind_SetGR@PLT

    mov eax, _URC_INSTALL_CONTEXT

.L_pers_ret:
    pop r14
    pop r13
    pop r12
    pop rbx
    pop rbp
    ret
    .cfi_endproc
.size _personality, .-_personality
