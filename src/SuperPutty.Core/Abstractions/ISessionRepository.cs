/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Abstractions
{
    public interface ISessionRepository
    {
        Task<IReadOnlyList<SessionRecord>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<SessionRecord?> GetByIdAsync(string sessionId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SessionRecord>> SearchByTagAsync(string tag, CancellationToken cancellationToken = default);
        Task UpsertAsync(SessionRecord session, CancellationToken cancellationToken = default);
        Task DeleteAsync(string sessionId, CancellationToken cancellationToken = default);
    }
}
